"""The service knows the closed list of kinds the core fixes: the two lists are the same."""

import re
from typing import get_args

from language_service.recognizers.occurrence_kind import OccurrenceKind
from support.contract_fixtures import fixture_directory

LIST = fixture_directory().parents[2] / "src/Core.Boundary.Contracts/OccurrenceKinds.cs"


def kinds_of_the_core() -> set[str]:
    initializers = re.findall(r"\{([^{}]*)\}", LIST.read_text(encoding="utf-8"))
    return {kind for body in initializers for kind in re.findall(r'"([A-Z_]+)"', body)}


def test_the_service_lists_the_kinds_the_core_knows() -> None:
    assert set(get_args(OccurrenceKind.__value__)) == kinds_of_the_core()


def test_the_core_list_is_read_whole() -> None:
    assert kinds_of_the_core() == {
        "PERSON",
        "LOCATION",
        "ORGANIZATION",
        "CREDENTIAL",
        "SECRET",
        "PASSWORD",
        "TOKEN",
        "API_KEY",
        "PRIVATE_KEY",
    }
