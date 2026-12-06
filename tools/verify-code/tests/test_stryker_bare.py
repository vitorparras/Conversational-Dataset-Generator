"""Tests for the configuration of a part that skips the coverage of each test (#935): Stryker tests
each mutant of a method every test runs through against the whole suite anyway, so a part holding
only those needs no coverage per test. What runs once per test process, a static initializer or a
method it calls, keeps the coverage: without it one test server meets every mutant, and the static
holds the value of the first (#1051)."""

from __future__ import annotations

import json
import tempfile
import unittest
from pathlib import Path

from steps.mutation_members import slices
from steps.stryker_config import configuration

from . import support

PROJECT = "Core.X"
LIST = """namespace Core.X;

public static class Columns
{
    private const string Table = "t";

    public static IReadOnlyList<string> All { get; } =
    [
        "a",
        "b",
    ];

    public static int Count(int n)
    {
        return n + 1;
    }
}
"""
#: The files of ``SUITE_WIDE``: ``ContentTransaction`` runs in every test, ``ContentQueries`` from
#: the static ``All``.
WIDE_PROJECT = "Core.Persistence"
WIDE = {
    "Content/ContentTransaction.cs": """namespace Core.X;

public sealed class ContentTransaction
{
    public static Task OpenAsync(NpgsqlDataSource dataSource, Declaration declare,
        IsolationLevel isolation, CancellationToken cancellationToken)
    {
        return Run(dataSource, declare, isolation, cancellationToken);
    }

    private static Task DeclareAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Declaration declare, CancellationToken cancellationToken)
    {
        return Run(connection, transaction, declare, cancellationToken);
    }
}
""",
    "Content/ContentQueries.cs": """namespace Core.X;

public static class ContentQueries
{
    private static bool Exposed(FieldInfo field, Type type) => field.DeclaringType == type;

    private static bool IsQuery(FieldInfo field) => field.IsLiteral && field.Name != "x";
}
""",
}


class BareConfigurationTests(unittest.TestCase):
    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        self.root = Path(self._tmp.name)
        support.write(self.root, f"core/src/{PROJECT}/Columns.cs", LIST)
        self.tests = (self.root / "core/tests/Core.X.Tests/Core.X.Tests.csproj",)
        found = slices(LIST)
        self.elements = [(a, b) for a, b, w in found if getattr(w, "suite", False)]
        self.method = next((a, b) for a, b, _ in found if "Count" in LIST[a:b])

    def options(self, *patterns: str) -> dict[str, object]:
        text = configuration(PROJECT, patterns, self.tests)
        return json.loads(text)["stryker-config"]

    def wide_options(self, name: str, method: str) -> dict[str, object]:
        """The options of a part that holds only ``method`` of ``name``, a file of ``WIDE``."""
        for file, text in WIDE.items():
            support.write(self.root, f"core/src/{WIDE_PROJECT}/{file}", text)
        a, b = next((a, b) for a, b, _ in slices(WIDE[name]) if f" {method}(" in WIDE[name][a:b])
        text = configuration(WIDE_PROJECT, (f"{name}{{{a}..{b}}}",), self.tests)
        return json.loads(text)["stryker-config"]

    def test_a_part_of_only_slices_of_a_static_initializer_keeps_the_coverage(self) -> None:
        spans = "".join(f"{{{a}..{b}}}" for a, b in self.elements)

        found = self.options(f"Columns.cs{spans}")

        self.assertNotIn("coverage-analysis", found)

    def test_a_part_of_only_a_method_every_test_runs_turns_the_coverage_of_each_test_off(
        self,
    ) -> None:
        for method in ("OpenAsync", "DeclareAsync"):
            found = self.wide_options("Content/ContentTransaction.cs", method)

            self.assertEqual(found.get("coverage-analysis"), "off", method)

    def test_a_part_of_only_a_method_a_static_initializer_calls_keeps_the_coverage(self) -> None:
        for method in ("Exposed", "IsQuery"):
            found = self.wide_options("Content/ContentQueries.cs", method)

            self.assertNotIn("coverage-analysis", found, method)

    def test_a_part_with_a_slice_outside_the_suite_keeps_the_coverage(self) -> None:
        (a, b), (c, d) = self.elements[0], self.method

        found = self.options(f"Columns.cs{{{a}..{b}}}{{{c}..{d}}}")

        self.assertNotIn("coverage-analysis", found)

    def test_a_glob_or_a_file_that_is_not_there_keeps_the_coverage(self) -> None:
        for patterns in (("**/*.cs",), ("**/*.cs", "!Other/**/*.cs"), ("Missing.cs{0..10}",)):
            self.assertNotIn("coverage-analysis", self.options(*patterns), patterns)

    def test_the_rest_of_the_configuration_does_not_change(self) -> None:
        a, b = self.elements[0]

        found = self.options(f"Columns.cs{{{a}..{b}}}")

        self.assertEqual(found["mutate"], [f"Columns.cs{{{a}..{b}}}"])
        self.assertEqual((found["test-runner"], found["concurrency"]), ("mtp", 1))
        self.assertEqual(found["thresholds"], {"high": 100, "low": 0, "break": 0})


if __name__ == "__main__":
    unittest.main()
