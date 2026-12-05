"""The service knows the closed list of kinds the core fixes: the two lists are the same."""

import re
from typing import get_args

from language_service.recognizers.occurrence_kind import OccurrenceKind
from support.contract_fixtures import fixture_directory

LIST = fixture_directory().parents[2] / "src/Core.Boundary.Contracts/OccurrenceKinds.cs"


def kinds_of_the_core() -> set[str]:
    sets = [line for line in LIST.read_text(encoding="utf-8").splitlines() if "HashSet<" in line]
    return {kind for line in sets for kind in re.findall(r'"([A-Z_]+)"', line)}


def test_the_service_lists_the_kinds_the_core_knows() -> None:
    assert set(get_args(OccurrenceKind.__value__)) == kinds_of_the_core()


def test_the_core_list_is_read_whole() -> None:
    assert {"PERSON", "LOCATION", "ORGANIZATION", "PRIVATE_KEY"} <= kinds_of_the_core()
