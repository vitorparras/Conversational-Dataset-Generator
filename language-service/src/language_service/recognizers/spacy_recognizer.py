"""The recognizer over a spaCy model: its named entities, each with a kind of the closed list."""

import threading
from collections.abc import Mapping, Sequence
from typing import Final

from spacy.language import Language
from spacy.tokens import Doc

from language_service.recognizers.base import Occurrence, OccurrenceKind

KINDS: Final[Mapping[str, OccurrenceKind]] = {
    "PER": "PERSON",
    "LOC": "LOCATION",
    "ORG": "ORGANIZATION",
}


def occurrences_of(doc: Doc) -> tuple[Occurrence, ...]:
    """Each entity of ``doc`` whose label has a kind, in code points; other labels are left out."""
    return tuple(
        Occurrence(
            entity.start_char,
            entity.end_char,
            KINDS[entity.label_],
            entity.root.pos_,
            entity.root.dep_,
        )
        for entity in doc.ents
        if entity.label_ in KINDS
    )


class SpacyRecognizer:
    """Finds the entities of one loaded model; one analysis at a time, as spaCy promises no more."""

    def __init__(self, model: Language) -> None:
        self._model = model
        self._lock = threading.Lock()
        meta = model.meta
        self._model_version = f"{meta['lang']}_{meta['name']}-{meta['version']}"

    @property
    def model_version(self) -> str | None:
        return self._model_version

    def recognize(self, texts: list[str], language: str) -> Sequence[Sequence[Occurrence]]:
        """The texts in one batch of the model: each read alone, faster than one by one."""
        with self._lock:
            return [occurrences_of(doc) for doc in self._model.pipe(texts)]
