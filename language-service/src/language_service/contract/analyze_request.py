"""The request of the analysis route."""

from typing import Final

from pydantic import Field

from language_service.contract.message import Message

REFERENCE_PATTERN: Final = r"^[A-Za-z0-9_-]{1,64}$"
#: The most characters a request carries, across all of its texts: the most bytes the core admits
#: in a file.
MOST_CHARACTERS: Final = 16 * 1024 * 1024


class AnalyzeRequest(Message):
    """What the core sends: the text, its language, an opaque reference and the contract version."""

    text: str = Field(max_length=MOST_CHARACTERS)
    language: str
    reference: str = Field(pattern=REFERENCE_PATTERN)
    contract_version: str
