"""The spaCy recognizer: the label map, code point offsets, the model version and the real model."""

from collections.abc import Iterator
from http import HTTPStatus

import pytest
import spacy
from fastapi.testclient import TestClient
from spacy.tokens import Doc

from language_service.app import create_app, load_recognizer
from language_service.recognizers.base import Recognizer
from language_service.recognizers.occurrence import Occurrence
from language_service.recognizers.spacy_recognizer import occurrences_of
from support.synthetic import ANALYZE_BODY, SECRET, SECRET_HEADER

# One code point before the names, two UTF-16 units: an offset counted in units is off by one.
WORDS = ["\U0001f600", "PESSOA_A", "foi", "a", "LUGAR_B", "com", "ORG_C", "e", "OBRA_D"]
POS = ["SYM", "PROPN", "AUX", "ADP", "PROPN", "ADP", "PROPN", "CCONJ", "PROPN"]
DEPS = ["dep", "nsubj", "ROOT", "case", "obl", "case", "obl", "cc", "conj"]
HEADS = [2, 2, 2, 4, 2, 6, 2, 8, 6]
ENTS = ["O", "B-PER", "O", "O", "B-LOC", "O", "B-ORG", "O", "B-MISC"]
SENTENCE = "PESSOA_A ligou para PESSOA_B em CIDADE_C."


def _doc() -> Doc:
    spaces = [True] * (len(WORDS) - 1) + [False]
    vocab = spacy.blank("pt").vocab
    return Doc(vocab, WORDS, spaces, pos=POS, deps=DEPS, heads=HEADS, ents=ENTS)


@pytest.fixture(scope="module")
def recognizer() -> Iterator[Recognizer]:
    loaded = load_recognizer()
    assert loaded is not None
    yield loaded


def test_person_location_and_organization_take_their_kinds_at_code_point_offsets() -> None:
    found = occurrences_of(_doc())

    assert found == (
        Occurrence(2, 10, "PERSON", "PROPN", "nsubj"),
        Occurrence(17, 24, "LOCATION", "PROPN", "obl"),
        Occurrence(29, 34, "ORGANIZATION", "PROPN", "obl"),
    )


def test_an_entity_without_a_kind_of_the_list_is_left_out() -> None:
    doc = _doc()

    found = occurrences_of(doc)

    assert doc.text.index("OBRA_D") not in {occurrence.start for occurrence in found}


def test_the_installed_model_names_exactly_the_four_labels_the_map_knows() -> None:
    labels = spacy.load("pt_core_news_md").meta["labels"]["ner"]

    assert set(labels) == {"PER", "LOC", "ORG", "MISC"}


def test_model_version_is_the_model_package_and_its_version(recognizer: Recognizer) -> None:
    assert recognizer.model_version == "pt_core_news_md-3.8.0"


def test_the_service_with_the_model_finds_a_person_and_a_place(recognizer: Recognizer) -> None:
    client = TestClient(create_app(SECRET, recognizer))

    response = client.post(
        "/analyze", json={**ANALYZE_BODY, "text": SENTENCE}, headers=SECRET_HEADER
    )

    body = response.json()
    assert response.status_code == HTTPStatus.OK
    assert {occurrence["kind"] for occurrence in body["occurrences"]} == {"PERSON", "LOCATION"}
    assert body["model_version"] == "pt_core_news_md-3.8.0"
