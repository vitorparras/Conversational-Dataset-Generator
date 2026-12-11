"""The port every recognizer fills, and what it speaks of: occurrences of a closed list of kinds."""

from collections.abc import Sequence
from dataclasses import dataclass
from typing import Literal, Protocol

#: The kinds an occurrence may have, the closed list the core fixes; any other kind is refused.
type OccurrenceKind = Literal["PERSON", "LOCATION", "ORGANIZATION"]


@dataclass(frozen=True)
class Occurrence:
    """A half-open span of code points, its kind, and the part of speech and role of its head."""

    start: int
    end: int
    kind: OccurrenceKind
    part_of_speech: str
    syntactic_role: str


class Recognizer(Protocol):
    """Finds occurrences in each text, read alone, and holds no state about earlier texts."""

    @property
    def model_version(self) -> str | None:
        """The version of the model behind the answers; None when there is no model."""
        ...

    def recognize(self, texts: list[str], language: str) -> Sequence[Sequence[Occurrence]]:
        """The occurrences of each text in its order, in code point offsets; empty when none."""
        ...
