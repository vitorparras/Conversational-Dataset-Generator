"""The spaCy recognizer: the label map, code point offsets, the model version and the real model."""

import json
import threading
import time
from collections.abc import Callable, Iterable, Iterator
from http import HTTPStatus
from typing import cast

import pytest
import spacy
from fastapi.testclient import TestClient
from spacy.language import Language
from spacy.tokens import Doc

from language_service.app import create_app, load_recognizer
from language_service.recognizers.base import Occurrence, Recognizer
from language_service.recognizers.spacy_recognizer import SpacyRecognizer, occurrences_of
from support.contract_fixtures import fixture_directory
from support.synthetic import ANALYZE_BODY, SECRET, SECRET_HEADER

# One code point before the names, two UTF-16 units: an offset counted in units is off by one.
# The person spans two words and its head is the second, so its class is not the first word's.
WORDS = ["😀", "DONA", "PESSOA_A", "foi", "a", "LUGAR_B", "com", "ORG_C", "e", "OBRA_D"]
POS = ["SYM", "NOUN", "PROPN", "AUX", "ADP", "PROPN", "ADP", "PROPN", "CCONJ", "PROPN"]
DEPS = ["dep", "nmod", "nsubj", "ROOT", "case", "obl", "case", "obl", "cc", "conj"]
HEADS = [3, 2, 3, 3, 5, 3, 7, 3, 9, 7]
ENTS = ["O", "B-PER", "I-PER", "O", "O", "B-LOC", "O", "B-ORG", "O", "B-MISC"]
SENTENCE = "PESSOA_A ligou para PESSOA_B em CIDADE_C."
# Accents, an emoji, quotes, two-word names and organizations: the pipes left out touch none.
SENTENCES = [
    SENTENCE,
    "A ação da ORG_D começou às três horas em CIDADE_E, disse PESSOA_F.",
    "😀 PESSOA_G DE_H viajou para PAIS_I com a ORG_J no último verão.",
    "Ontem, PESSOA_K e PESSOA_L saíram da ORG_M às pressas.",
    "Ela respondeu: «PESSOA_N não está em CIDADE_O.»",
    "No bairro BAIRRO_P, PESSOA_Q fundou a ORG_R em março.",
]

# Synthetic texts, each also as a sentence, and the kinds the model finds in both, which the core
# replays with no service.
MEASURED = json.loads(
    (fixture_directory().parent / "free-text" / "measured-names.json").read_text(encoding="utf-8")
)
MEASURED_TEXTS: list[str] = [case["text"] for case in MEASURED["texts"]]
MEASURED_SENTENCES: list[str] = [case["sentence"] for case in MEASURED["texts"]]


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
        Occurrence(2, 15, "PERSON", "PROPN", "nsubj"),
        Occurrence(22, 29, "LOCATION", "PROPN", "obl"),
        Occurrence(34, 39, "ORGANIZATION", "PROPN", "obl"),
    )


def test_the_installed_model_names_exactly_the_four_labels_the_map_knows() -> None:
    labels = spacy.load("pt_core_news_md").meta["labels"]["ner"]

    assert set(labels) == {"PER", "LOC", "ORG", "MISC"}


def test_model_version_is_the_model_package_and_its_version(recognizer: Recognizer) -> None:
    assert recognizer.model_version == "pt_core_news_md@3.8.0"


@pytest.fixture(scope="module")
def whole() -> Language:
    return spacy.load("pt_core_news_md")


@pytest.mark.parametrize("sentence", SENTENCES)
def test_the_pipes_left_out_change_nothing_the_recognizer_reads(
    recognizer: Recognizer, whole: Language, sentence: str
) -> None:
    found = recognizer.recognize([sentence], "pt")

    assert list(found) == [occurrences_of(whole(sentence))]


def test_texts_read_in_one_batch_find_what_each_finds_alone(
    recognizer: Recognizer, whole: Language
) -> None:
    found = recognizer.recognize(SENTENCES, "pt")

    assert list(found) == [occurrences_of(whole(sentence)) for sentence in SENTENCES]


def test_the_service_with_the_model_finds_a_person_and_a_place(recognizer: Recognizer) -> None:
    client = TestClient(create_app(SECRET, recognizer))

    response = client.post(
        "/analyze", json={**ANALYZE_BODY, "text": SENTENCE}, headers=SECRET_HEADER
    )

    body = response.json()
    assert response.status_code == HTTPStatus.OK
    assert {occurrence["kind"] for occurrence in body["occurrences"]} == {"PERSON", "LOCATION"}
    assert body["model_version"] == "pt_core_news_md@3.8.0"


def test_the_answers_the_core_replays_are_those_of_the_installed_model(
    recognizer: Recognizer,
) -> None:
    found = recognizer.recognize(MEASURED_TEXTS + MEASURED_SENTENCES, "pt")

    kinds = [[occurrence.kind for occurrence in occurrences] for occurrences in found]
    recorded = [case["found"] for case in MEASURED["texts"]]
    recorded += [case["foundInSentence"] for case in MEASURED["texts"]]
    hint = "Another model answers: docs/pesquisa/010-validacao.md says how to record it."
    assert recognizer.model_version == MEASURED["model"], hint
    assert kinds == recorded, hint


def _stopped_and_missed(stops: Iterable[bool]) -> tuple[int, int]:
    """How many texts with no name are stopped, and how many with a name are not."""
    named = [case["kind"].endswith("name") for case in MEASURED["texts"]]
    pairs = list(zip(named, stops, strict=True))
    return pairs.count((False, True)), pairs.count((True, False))


def test_asking_also_with_the_sentence_misses_half_the_names_and_stops_five_more_texts() -> None:
    alone = [bool(case["found"]) for case in MEASURED["texts"]]
    both = [bool(case["found"] or case["foundInSentence"]) for case in MEASURED["texts"]]

    assert _stopped_and_missed(alone) == (19, 12)
    assert _stopped_and_missed(both) == (24, 6)


@pytest.mark.parametrize(("rewrite", "measured"), [(str.title, (28, 6)), (str.lower, (22, 9))])
def test_asking_again_with_the_text_rewritten_misses_fewer_names_and_stops_more_texts(
    recognizer: Recognizer, rewrite: Callable[[str], str], measured: tuple[int, int]
) -> None:
    again = recognizer.recognize([rewrite(text) for text in MEASURED_TEXTS], "pt")

    either = [
        bool(case["found"] or found) for case, found in zip(MEASURED["texts"], again, strict=True)
    ]
    assert _stopped_and_missed(either) == measured


def test_keeping_only_proper_nouns_stops_fewer_texts_and_misses_more_names(
    recognizer: Recognizer,
) -> None:
    found = recognizer.recognize(MEASURED_TEXTS, "pt")

    proper = [any(one.part_of_speech == "PROPN" for one in occurrences) for occurrences in found]
    assert _stopped_and_missed(proper) == (9, 30)


class _CountingModel:
    """A model stand-in that records each batch and how many ran at once while being read."""

    def __init__(self) -> None:
        self.meta = {"lang": "pt", "name": "zqx_marker", "version": "0"}
        self.batches: list[list[str]] = []
        self.running = 0
        self.most = 0

    def pipe(self, texts: Iterable[str]) -> Iterator[Doc]:
        batch = list(texts)
        self.batches.append(batch)
        self.running += 1
        self.most = max(self.most, self.running)
        try:
            for text in batch:
                time.sleep(0.05)
                yield Doc(spacy.blank("pt").vocab, [text])
        finally:
            self.running -= 1


def test_the_texts_go_to_the_model_in_one_batch_with_one_answer_each() -> None:
    model = _CountingModel()
    recognizer = SpacyRecognizer(cast(Language, model))

    found = recognizer.recognize(["ZQX_A", "ZQX_B", "ZQX_C"], "pt")

    assert (model.batches, len(found)) == ([["ZQX_A", "ZQX_B", "ZQX_C"]], 3)


def test_two_analyses_at_once_run_one_after_the_other() -> None:
    model = _CountingModel()
    recognizer = SpacyRecognizer(cast(Language, model))
    threads = [
        threading.Thread(target=recognizer.recognize, args=(["ZQX_MARKER"], "pt")) for _ in range(2)
    ]

    for thread in threads:
        thread.start()
    for thread in threads:
        thread.join()

    assert model.most == 1
