"""The size gate at the HTTP border: a body past the most bytes is refused before the application.

A declared length past the most is refused without reading the body. A body without a declared
length, sent in chunks, is counted as it arrives and refused as soon as it passes the most; under
it, the chunks are handed to the application as they came.
"""

from typing import Final

from starlette.responses import JSONResponse
from starlette.types import ASGIApp, Message, Receive, Scope, Send

from language_service.contract.analyze_request import MOST_CHARACTERS
from language_service.gate import HTTP_BAD_REQUEST, header_of

LENGTH_HEADER: Final = b"content-length"
#: A character arrives as at most 12 bytes (the JSON escape of a surrogate pair); the fields
#: around the texts fit in as many bytes again as the texts have characters.
MOST_BODY_BYTES: Final = 13 * MOST_CHARACTERS


class BodyLimit:
    """Refuses with 400 ``invalid_request`` a body past ``most`` bytes, declared or received."""

    def __init__(self, app: ASGIApp, most: int = MOST_BODY_BYTES) -> None:
        self._app = app
        self._most = most

    async def __call__(self, scope: Scope, receive: Receive, send: Send) -> None:
        if scope["type"] != "http":
            await self._app(scope, receive, send)
            return
        declared = header_of(scope, LENGTH_HEADER)
        if declared is not None:
            if declared.isdigit() and int(declared) <= self._most:
                await self._app(scope, receive, send)
            else:
                await refuse(scope, receive, send)
            return
        received = await self._received(receive)
        if received is None:
            await refuse(scope, receive, send)
        else:
            await self._app(scope, replay(received, receive), send)

    async def _received(self, receive: Receive) -> list[Message] | None:
        """The messages of the body up to its last, or None once they pass the most bytes."""
        messages: list[Message] = []
        size = 0
        while True:
            message = await receive()
            messages.append(message)
            if message["type"] != "http.request":
                return messages
            size += len(message.get("body", b""))
            if size > self._most:
                return None
            if not message.get("more_body", False):
                return messages


async def refuse(scope: Scope, receive: Receive, send: Send) -> None:
    """Answer 400 ``invalid_request``, the refusal of a request outside the contract."""
    refusal = JSONResponse({"error": "invalid_request"}, status_code=HTTP_BAD_REQUEST)
    await refusal(scope, receive, send)


def replay(messages: list[Message], receive: Receive) -> Receive:
    """``receive`` that hands over ``messages`` first, then whatever ``receive`` gives."""
    pending = iter(messages)

    async def receiving() -> Message:
        return next(pending, None) or await receive()

    return receiving
