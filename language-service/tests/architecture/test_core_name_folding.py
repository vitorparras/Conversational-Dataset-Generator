"""The core accepts the authors the name rule joins: its table folds each character as the rule."""

from language_service.recognizers.name_rule import fold
from support.contract_fixtures import fixture_directory

TABLE = fixture_directory().parents[2] / "src/Core.Boundary/Text/ServiceNameFolding.cs"
SURROGATES = range(0xD800, 0xE000)
HANGUL_SYLLABLES = range(0xAC00, 0xD7A4)


def folds_of_the_core() -> dict[int, str]:
    folds: dict[int, str] = {}
    point = 0
    for entry in TABLE.read_text(encoding="utf-8").split('"""')[1].split():
        if entry.endswith(":"):
            point = int(entry[:-1], 16)
        else:
            folds[point] = "".join(chr(int(code, 16)) for code in entry.split("+") if code)
            point += 1
    return folds


def test_the_core_folds_each_character_as_the_name_rule() -> None:
    points = (p for p in range(0x110000) if p not in SURROGATES and p not in HANGUL_SYLLABLES)
    folds = {point: fold(f"x{chr(point)}x")[1:-1] for point in points}

    assert folds_of_the_core() == {p: folded for p, folded in folds.items() if folded != chr(p)}
