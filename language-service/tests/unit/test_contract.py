"""The contract models: strict, closed to unknown fields, immutable, without a confidence field."""

import dataclasses
import json

import pytest
from pydantic import ValidationError

from language_service.contract import (
    AnalyzeItemRequest,
    AnalyzeItemResponse,
    AnalyzeRequest,
    AnalyzeResponse,
    GroupedOccurrence,
    HealthResponse,
    VersionResponse,
)
from support.recognizers import OCCURRENCE, OCCURRENCE_JSON
from support.synthetic import ANALYZE_BODY, MARKER

VERSION = {"service_version": "0.1.0", "contract_version": "2", "model_version": None}
RESPONSE_WITH_A_TEXT_OFFSET = (
    '{"occurrences": [{"start": "0", "end": 3, "kind": "PERSON", '
    '"part_of_speech": "PROPN", "syntactic_role": "obj"}], "model_version": null}'
)


def test_request_accepts_the_four_fields_of_the_contract() -> None:
    request = AnalyzeRequest(**ANALYZE_BODY)

    assert request.text == MARKER


#: The most characters a request carries, across all of its texts (issue #1136).
MOST_CHARACTERS = 16 * 1024 * 1024
ITEM_FIELDS = {"language": "pt", "reference": "r1", "contract_version": "2"}


def item_of(*lengths: int) -> dict[str, object]:
    return {**ITEM_FIELDS, "texts": [{"text": "x" * length, "author": None} for length in lengths]}


def test_request_takes_a_text_of_the_most_characters() -> None:
    assert (
        len(AnalyzeRequest(**{**ANALYZE_BODY, "text": "x" * MOST_CHARACTERS}).text)
        == MOST_CHARACTERS
    )


def test_request_refuses_a_text_past_the_most_characters() -> None:
    with pytest.raises(ValidationError):
        AnalyzeRequest(**{**ANALYZE_BODY, "text": "x" * (MOST_CHARACTERS + 1)})


def test_item_request_takes_texts_whose_sum_is_the_most_characters() -> None:
    request = AnalyzeItemRequest.model_validate(item_of(MOST_CHARACTERS - 1, 1))

    assert sum(len(text.text) for text in request.texts) == MOST_CHARACTERS


def test_item_request_refuses_texts_whose_sum_passes_the_most_characters() -> None:
    with pytest.raises(ValidationError):
        AnalyzeItemRequest.model_validate(item_of(MOST_CHARACTERS, 1))


def test_request_refuses_an_unknown_field() -> None:
    with pytest.raises(ValidationError):
        AnalyzeRequest.model_validate({**ANALYZE_BODY, "unknown": "x"})


def test_request_refuses_a_value_the_lax_mode_would_coerce() -> None:
    with pytest.raises(ValidationError):
        AnalyzeRequest.model_validate({**ANALYZE_BODY, "text": MARKER.encode("ascii")})


def test_request_is_immutable() -> None:
    request = AnalyzeRequest(**ANALYZE_BODY)

    with pytest.raises(ValidationError):
        request.text = "changed"


def test_response_refuses_a_confidence_field() -> None:
    with pytest.raises(ValidationError):
        AnalyzeResponse.model_validate(
            {"occurrences": (), "model_version": None, "confidence": 1.0}
        )


def test_response_refuses_an_offset_the_lax_mode_would_coerce() -> None:
    with pytest.raises(ValidationError):
        AnalyzeResponse.model_validate_json(RESPONSE_WITH_A_TEXT_OFFSET)


def test_response_accepts_the_same_json_with_a_numeric_offset() -> None:
    response = AnalyzeResponse.model_validate_json(RESPONSE_WITH_A_TEXT_OFFSET.replace('"0"', "0"))

    assert response.occurrences == (OCCURRENCE,)


@pytest.mark.parametrize(
    "kind",
    ["person", "PLACE", "", "CREDENTIAL", "SECRET", "PASSWORD", "TOKEN", "API_KEY", "PRIVATE_KEY"],
)
def test_response_refuses_a_kind_outside_the_list(kind: str) -> None:
    with pytest.raises(ValidationError, match="kind"):
        AnalyzeResponse.model_validate_json(
            RESPONSE_WITH_A_TEXT_OFFSET.replace('"0"', "0").replace("PERSON", kind)
        )


@pytest.mark.parametrize(
    "kind", ["person", "CREDENTIAL", "SECRET", "PASSWORD", "TOKEN", "API_KEY", "PRIVATE_KEY"]
)
def test_item_occurrence_refuses_a_kind_outside_the_list(kind: str) -> None:
    occurrence = {**OCCURRENCE_JSON, "kind": kind, "text_index": 0, "group": 0}

    with pytest.raises(ValidationError, match="kind"):
        GroupedOccurrence.model_validate_json(json.dumps(occurrence))


@pytest.mark.parametrize("kind", ["LOCATION", "ORGANIZATION"])
def test_item_occurrence_accepts_a_kind_of_the_list(kind: str) -> None:
    occurrence = {**OCCURRENCE_JSON, "kind": kind, "text_index": 0, "group": 0}

    assert GroupedOccurrence.model_validate_json(json.dumps(occurrence)).kind == kind


def test_response_carries_an_occurrence_with_its_five_fields() -> None:
    response = AnalyzeResponse(occurrences=(OCCURRENCE,), model_version="m@1")

    assert response.model_dump(mode="json")["occurrences"] == [OCCURRENCE_JSON]


def test_response_is_immutable() -> None:
    response = AnalyzeResponse(occurrences=(), model_version=None)

    with pytest.raises(ValidationError):
        response.model_version = "changed"


def test_occurrence_is_immutable() -> None:
    with pytest.raises(dataclasses.FrozenInstanceError):
        OCCURRENCE.__setattr__("start", 1)


def test_health_response_refuses_an_unknown_field() -> None:
    with pytest.raises(ValidationError):
        HealthResponse.model_validate({"status": "ok", "unknown": "x"})


def test_version_response_refuses_an_unknown_field() -> None:
    with pytest.raises(ValidationError):
        VersionResponse.model_validate({**VERSION, "unknown": "x"})


def test_version_response_refuses_a_value_the_lax_mode_would_coerce() -> None:
    with pytest.raises(ValidationError):
        VersionResponse.model_validate({**VERSION, "service_version": b"0.1.0"})


MODEL_VERSIONS_OUT_OF_FORM = (
    "",
    "m",
    "m-1",
    "m@",
    "@1",
    "m@1@2",
    "m @1",
    "m@1\n",
    "m@" + "1" * 127,
)


@pytest.mark.parametrize("version", MODEL_VERSIONS_OUT_OF_FORM)
def test_every_answer_refuses_a_model_version_out_of_the_form(version: str) -> None:
    for refusing in (
        lambda: AnalyzeResponse(occurrences=(), model_version=version),
        lambda: AnalyzeItemResponse(occurrences=(), author_groups=(), model_version=version),
        lambda: VersionResponse.model_validate({**VERSION, "model_version": version}),
    ):
        with pytest.raises(ValidationError):
            refusing()


@pytest.mark.parametrize("version", ["pt_core_news_md@3.8.0", "m@1+zqx-2", "m@" + "1" * 126])
def test_version_response_accepts_a_name_and_a_version(version: str) -> None:
    answer = VersionResponse.model_validate({**VERSION, "model_version": version})

    assert answer.model_version == version


def test_health_response_accepts_the_contract_shape() -> None:
    assert HealthResponse.model_validate({"status": "ok"}).status == "ok"
