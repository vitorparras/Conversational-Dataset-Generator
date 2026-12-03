"""The tests of the coreference tool keep to code rule 7."""

import ast
from pathlib import Path

from support.code_rules import Source, check, production_sources
from support.conditionals import filtered_comprehensions

TESTS = Path(__file__).resolve().parents[1]


def test_no_test_of_the_coreference_tool_filters_in_a_comprehension() -> None:
    sources = (
        *production_sources(TESTS / "unit" / "coreference"),
        Source.read(TESTS / "support" / "coreference_chains.py"),
    )

    assert {"test_coreference_command.py", "test_coreference_measurement.py"} <= {
        source.name for source in sources
    }
    assert check(filtered_comprehensions, sources) == ()


def test_a_comprehension_with_a_filter_is_refused_and_one_without_is_not() -> None:
    text = "every = [n for n in (1, 2)]\nodd = [n for n in every if n % 2]\n"

    violations = filtered_comprehensions(Source("sample.py", text, ast.parse(text)))

    assert [(v.rule, v.line) for v in violations] == [("filtered_comprehension", 2)]
