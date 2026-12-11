"""The request of the item analysis route."""

from typing import Self

from pydantic import Field, model_validator

from language_service.contract.analyze_request import MOST_CHARACTERS, REFERENCE_PATTERN
from language_service.contract.item_text import ItemText
from language_service.contract.message import Message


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
