"""The messages of the HTTP border, as pydantic models: the only place a schema lives.

Offsets are code points, which is what Python indexes by; the core converts to its own unit. An
unknown field in either direction is an error, never something to ignore.
"""

from typing import Annotated, Final, Literal, Self

from pydantic import BaseModel, ConfigDict, Field, model_validator

from language_service.recognizers.base import Occurrence, OccurrenceKind

CONTRACT_VERSION: Final = "2"
REFERENCE_PATTERN: Final = r"^[A-Za-z0-9_-]{1,64}$"
#: The name of the model, an at sign and its version.
MODEL_VERSION_PATTERN: Final = r"^[A-Za-z0-9][A-Za-z0-9._-]*@[A-Za-z0-9][A-Za-z0-9._+-]*$"
ModelVersion = Annotated[str, Field(pattern=MODEL_VERSION_PATTERN, max_length=128)]
#: The most characters a request carries, across all of its texts: the most bytes the core admits
#: in a file.
MOST_CHARACTERS: Final = 16 * 1024 * 1024


class Message(BaseModel):
    """Base of every message: no extra field, no coercion, immutable."""

    model_config = ConfigDict(extra="forbid", strict=True, frozen=True)


class AnalyzeRequest(Message):
    """What the core sends: the text, its language, an opaque reference and the contract version."""

    text: str = Field(max_length=MOST_CHARACTERS)
    language: str
    reference: str = Field(pattern=REFERENCE_PATTERN)
    contract_version: str


class AnalyzeResponse(Message):
    """An empty list means analysed and nothing found; an unavailable service never answers."""

    occurrences: tuple[Occurrence, ...]
    model_version: ModelVersion | None


class ItemText(Message):
    """The text of one message and the name of its author; None when the text has no author."""

    text: str
    author: str | None


class AnalyzeItemRequest(Message):
    """What the core sends for an item: its texts in order, language, reference and version."""

    texts: list[ItemText]
    language: str
    reference: str = Field(pattern=REFERENCE_PATTERN)
    contract_version: str

    @model_validator(mode="after")
    def _within_the_most_characters(self) -> Self:
        if sum(len(text.text) for text in self.texts) > MOST_CHARACTERS:
            raise ValueError("texts past the most characters")
        return self


class GroupedOccurrence(Message):
    """Its text by index, a half-open span of code points in that text, its analysis and group."""

    text_index: int
    start: int
    end: int
    kind: OccurrenceKind
    part_of_speech: str
    syntactic_role: str
    group: int


class AuthorGroup(Message):
    """An author named in the request and the group its mentions share; never an occurrence."""

    author: str
    group: int


class AnalyzeItemResponse(Message):
    """Every occurrence in its text with its group, and one group for each author of the item."""

    occurrences: tuple[GroupedOccurrence, ...]
    author_groups: tuple[AuthorGroup, ...]
    model_version: ModelVersion | None


class HealthResponse(Message):
    """The service is up and the secret was accepted."""

    status: Literal["ok"]


class VersionResponse(Message):
    """Which service, which contract, which model; no model is an explicit null."""

    service_version: str
    contract_version: str
    model_version: ModelVersion | None
