"""The size gate: a body past the most bytes is refused with 400, declared before any read."""

import asyncio
import json
from http import HTTPStatus

from fastapi.testclient import TestClient
from starlette.types import Message, Receive, Scope, Send

from language_service.app import create_app
from language_service.gate import MOST_BODY_BYTES, BodyLimit
from support.asgi import Exchange
from support.recognizers import NOTHING
from support.synthetic import ANALYZE_BODY, SECRET, SECRET_HEADER

#: The most characters of a request, 16 Mi; a character arrives as at most 12 bytes of JSON.
MOST_CHARACTERS = 16 * 1024 * 1024


def length(size: int | bytes) -> tuple[bytes, bytes]:
    return (b"content-length", size if isinstance(size, bytes) else str(size).encode("ascii"))


class Chunks:
    """A body sent in chunks, without a declared length, recording what the application read."""

    def __init__(self, *chunks: bytes) -> None:
        self._messages: list[Message] = [
            {"type": "http.request", "body": chunk, "more_body": index < len(chunks) - 1}
            for index, chunk in enumerate(chunks)
        ]
        self.read_by_the_application = b""
        self.sent: list[Message] = []

    async def receive(self) -> Message:
        return self._messages.pop(0)

    async def send(self, message: Message) -> None:
        self.sent.append(message)

    async def application(self, scope: Scope, receive: Receive, send: Send) -> None:
        more = True
        while more:
            message = await receive()
            self.read_by_the_application += message["body"]
            more = message["more_body"]

    @property
    def unread(self) -> int:
        """How many chunks were never asked for."""
        return len(self._messages)

    @property
    def status(self) -> int | None:
        return next(
            (int(m["status"]) for m in self.sent if m["type"] == "http.response.start"), None
        )


def answer(exchange: Exchange) -> object:
    """The JSON of the answer the exchange was sent."""
    return json.loads(
        b"".join(m.get("body", b"") for m in exchange.sent if m["type"] == "http.response.body")
    )


def test_the_most_bytes_hold_the_most_characters_as_json_escapes() -> None:
    assert MOST_BODY_BYTES >= 12 * MOST_CHARACTERS


def test_declared_length_past_the_most_is_refused_without_reading_the_body() -> None:
    exchange = Exchange()
    gate = BodyLimit(exchange.application)

    asyncio.run(
        gate(Exchange.scope((length(MOST_BODY_BYTES + 1),)), exchange.receive, exchange.send)
    )

    assert (exchange.status, exchange.body_reads, exchange.application_calls) == (
        HTTPStatus.BAD_REQUEST,
        0,
        0,
    )


def test_declared_length_of_the_most_reaches_the_application() -> None:
    exchange = Exchange()
    gate = BodyLimit(exchange.application)

    asyncio.run(gate(Exchange.scope((length(MOST_BODY_BYTES),)), exchange.receive, exchange.send))

    assert exchange.application_calls == 1


def test_declared_length_that_is_not_a_number_is_refused() -> None:
    exchange = Exchange()
    gate = BodyLimit(exchange.application)

    asyncio.run(gate(Exchange.scope((length(b"-1"),)), exchange.receive, exchange.send))

    assert (exchange.status, exchange.application_calls) == (HTTPStatus.BAD_REQUEST, 0)


def test_chunks_past_the_most_are_refused_before_the_application() -> None:
    chunks = Chunks(b"ab", b"cd", b"e")
    gate = BodyLimit(chunks.application, most=4)

    asyncio.run(gate(Exchange.scope(), chunks.receive, chunks.send))

    assert (chunks.status, chunks.read_by_the_application) == (HTTPStatus.BAD_REQUEST, b"")


def test_chunks_are_refused_at_the_one_past_the_most_without_asking_for_the_rest() -> None:
    chunks = Chunks(b"ab", b"cde", b"never asked")
    gate = BodyLimit(chunks.application, most=4)

    asyncio.run(gate(Exchange.scope(), chunks.receive, chunks.send))

    assert (chunks.status, chunks.unread) == (HTTPStatus.BAD_REQUEST, 1)


def test_chunks_up_to_the_most_reach_the_application_as_they_came() -> None:
    chunks = Chunks(b"ab", b"cd")
    gate = BodyLimit(chunks.application, most=4)

    asyncio.run(gate(Exchange.scope(), chunks.receive, chunks.send))

    assert (chunks.status, chunks.read_by_the_application) == (None, b"abcd")


def test_analyze_route_refuses_a_declared_length_past_the_most_before_reading_it() -> None:
    exchange = Exchange()
    scope = {
        **Exchange.scope(
            ((b"x-service-secret", SECRET), length(MOST_BODY_BYTES + 1)),
        ),
        "path": "/analyze",
        "query_string": b"",
    }

    asyncio.run(create_app(SECRET, NOTHING)(scope, exchange.receive, exchange.send))

    assert (exchange.status, exchange.body_reads, answer(exchange)) == (
        HTTPStatus.BAD_REQUEST,
        0,
        {"error": "invalid_request"},
    )


def test_analyze_route_checks_the_secret_before_counting_a_body_in_chunks() -> None:
    exchange = Exchange()
    scope = {**Exchange.scope(), "path": "/analyze", "query_string": b""}

    asyncio.run(create_app(SECRET, NOTHING)(scope, exchange.receive, exchange.send))

    assert (exchange.status, exchange.body_reads) == (HTTPStatus.UNAUTHORIZED, 0)


def test_analyze_route_refuses_a_text_past_the_most_characters(client: TestClient) -> None:
    body = json.dumps({**ANALYZE_BODY, "text": "x" * (MOST_CHARACTERS + 1)})

    response = client.post("/analyze", content=body, headers=SECRET_HEADER)

    assert (response.status_code, response.json()) == (
        HTTPStatus.BAD_REQUEST,
        {"error": "invalid_request"},
    )
