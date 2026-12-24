"""Tests for the configuration of a part that skips the coverage of each test (#935): Stryker tests
each mutant of a method every test runs through against the whole suite anyway, so a part holding
only those needs no coverage per test. A static initializer keeps the coverage, the only thing that
tells Stryker its mutants are static (#1051)."""

from __future__ import annotations

import json
import tempfile
import unittest
from pathlib import Path

from ci.mutation.mutation_members import slices
from ci.mutation.stryker_config import configuration

from . import fakes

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
#: The file of ``SUITE_WIDE``: ``ContentTransaction`` runs in every test.
WIDE_PROJECT = "Core.Persistence"
TRANSACTION = "Content/ContentTransaction.cs"
WIDE = {
    TRANSACTION: """namespace Core.X;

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
}


class BareConfigurationTests(unittest.TestCase):
    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        self.root = Path(self._tmp.name)
        fakes.write(self.root, f"core/src/{PROJECT}/Columns.cs", LIST)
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
            fakes.write(self.root, f"core/src/{WIDE_PROJECT}/{file}", text)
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

    def test_a_part_with_a_slice_outside_the_suite_keeps_the_coverage(self) -> None:
        (a, b), (c, d) = self.elements[0], self.method

        found = self.options(f"Columns.cs{{{a}..{b}}}{{{c}..{d}}}")

        self.assertNotIn("coverage-analysis", found)

    def test_a_part_with_a_piece_of_a_member_keeps_the_coverage(self) -> None:
        text = WIDE[TRANSACTION]
        (a, b), (e, f) = (
            next((a, b) for a, b, _ in slices(text) if f" {method}(" in text[a:b])
            for method in ("OpenAsync", "DeclareAsync")
        )
        fakes.write(self.root, f"core/src/{WIDE_PROJECT}/{TRANSACTION}", text)
        fakes.write(self.root, f"core/src/{WIDE_PROJECT}/Columns.cs", LIST)
        c, d = self.method

        for patterns in (
            (f"Columns.cs{{{c + 9}..{d - 9}}}",),
            (f"{TRANSACTION}{{{a}..{b}}}", f"Columns.cs{{{c + 9}..{d - 9}}}"),
            (f"{TRANSACTION}{{{a}..{b}}}{{{e + 9}..{f - 9}}}",),
        ):
            found = json.loads(configuration(WIDE_PROJECT, patterns, self.tests))

            self.assertNotIn("coverage-analysis", found["stryker-config"], patterns)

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
