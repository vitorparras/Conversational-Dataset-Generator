"""Tests for the argument the 017 leaves out of the mutation: its span goes to Stryker as
excluded and takes out no other mutant of the line, and the removal of a block left with no other
mutant stays out of the count, as Stryker leaves it when the argument runs."""

from __future__ import annotations

import json
import re
import tempfile
import unittest
from pathlib import Path
from typing import Any

from ci.mutation.mutant import Mutant, MutantStatus
from ci.mutation.stryker_config import excluded
from ci.mutation.stryker_report import read_stryker

from . import fakes
from . import mutation_fixture as fixture
from .mutation_samples import stryker_report, stryker_span, stryker_with_source

METHOD = "ConfigureAwait"
CONFIG = ".verify-code/mutation/core/Core.Platform.Logging/stryker-config.json"


class ExcludedSpanTests(unittest.TestCase):
    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        self.root = Path(self._tmp.name)

    def spans(self, text: str) -> list[tuple[int, int]]:
        """The spans taken out of a file with ``text``, in UTF-16 units from its first character."""
        (self.root / "A.cs").write_bytes(text.encode("utf-8"))
        patterns = excluded(self.root, ("A.cs{0..9}",), METHOD)
        return [(int(a), int(b)) for p in patterns for a, b in re.findall(r"\{(\d+)\.\.(\d+)\}", p)]

    def test_the_span_is_the_false_of_the_call_and_nothing_else_of_the_line(self) -> None:
        line = "await Run(false, a == b).ConfigureAwait(false); return false;"

        spans = self.spans(line)

        start = line.index("ConfigureAwait(") + len("ConfigureAwait(")
        self.assertEqual(spans, [(start, start + len("false"))])

    def test_each_call_of_a_file_has_its_span(self) -> None:
        line = "await A().ConfigureAwait(false);\nawait B().ConfigureAwait( false);\n"

        self.assertEqual([line[a:b] for a, b in self.spans(line)], ["false", "false"])

    def test_the_spans_count_utf16_units_without_the_byte_order_mark(self) -> None:
        line = "\N{GRINNING FACE}.ConfigureAwait(false)"

        spans = self.spans("\ufeff" + line)

        self.assertEqual(spans, [(line.index("false") + 1, line.index("false") + 6)])

    def test_what_the_reader_of_the_report_does_not_skip_is_not_excluded(self) -> None:
        for text in (
            "x.ConfigureAwait(true)",
            "x.ConfigureAwait(falsely)",
            "x.ConfigureAwait(!false)",
            "x.ConfigureAwait(\nfalse)",
            "x.Toggle(false)",
        ):
            with self.subTest(text):
                self.assertEqual(self.spans(text), [])

    def test_the_files_come_from_the_patterns_and_one_without_the_call_has_no_pattern(self) -> None:
        call = "x.ConfigureAwait(false)"
        fakes.write(self.root, "In/A.cs", call)
        fakes.write(self.root, "In/B.cs", "class B {}")
        fakes.write(self.root, "Out/C.cs", call)

        found = excluded(self.root, ("In/**/*.cs", "!In/Deep/**/*.cs"), METHOD)

        self.assertEqual(found, ("!In/A.cs{17..22}",))


class StepTests(fixture.MutationFixture):
    def test_the_step_hands_stryker_the_area_and_the_spans_left_out(self) -> None:
        fakes.write(
            self.root, "core/src/Core.Platform/Logging/Formatter.cs", "x.ConfigureAwait(false)"
        )

        self.run_step(fixture.ToolRunner(stryker=stryker_report("f", "Killed")))

        config = json.loads((self.root / CONFIG).read_text(encoding="utf-8"))["stryker-config"]
        expected = ["Logging/**/*.cs", "!Logging/Formatter.cs{17..22}"]
        self.assertEqual(config["mutate"], expected)


#: A block that holds one call, on one line so that columns say what is inside what.
BLOCK = "if (a) { await R().ConfigureAwait(false); }"
Report = dict[str, Any]


def mutation(name: str, text: str, status: str, source: str = BLOCK) -> Report:
    """A mutant whose span is where ``text`` sits in ``source``."""
    column = source.index(text) + 1
    return stryker_span(f"{name} mutation", "", (1, column, column + len(text)), status)


def block(status: str) -> Report:
    return mutation("Block removal", BLOCK[BLOCK.index("{") :], status)


def argument(status: str = "Ignored") -> Report:
    return mutation("Boolean", "false", status)


def statement(status: str) -> Report:
    return mutation("Statement", "await R().ConfigureAwait(false);", status)


class HollowBlockTests(unittest.TestCase):
    """The rule of the block, from what Stryker 5.0.0 does: it ignores the removal of a block that
    holds another mutant it did not leave out."""

    def read(self, *entries: Report) -> list[MutantStatus]:
        with tempfile.TemporaryDirectory() as holder:
            root = Path(holder)
            fakes.write(root, "r.json", stryker_with_source(str(root / "F.cs"), BLOCK, *entries))
            found: tuple[Mutant, ...] = read_stryker(root / "r.json", root, METHOD)
        return [mutant.status for mutant in found]

    def test_the_block_with_only_the_argument_is_not_counted_whatever_became_of_it(self) -> None:
        for status in ("Killed", "Survived", "Timeout", "NoCoverage"):
            with self.subTest(status):
                self.assertEqual(self.read(block(status), argument()), [MutantStatus.IGNORED] * 2)

    def test_a_mutant_that_never_ran_inside_the_block_does_not_change_that(self) -> None:
        for status in ("Ignored", "CompileError"):
            with self.subTest(status):
                found = self.read(block("Killed"), statement(status), argument())

                self.assertEqual(found[0], MutantStatus.IGNORED)

    def test_the_block_with_another_mutant_that_ran_counts(self) -> None:
        for status in ("Killed", "Survived", "Timeout", "NoCoverage", "RuntimeError"):
            with self.subTest(status):
                found = self.read(block("Survived"), statement(status), argument())

                self.assertEqual(found[0], MutantStatus.SURVIVED)

    def test_the_block_without_the_argument_counts(self) -> None:
        self.assertEqual(self.read(block("Killed")), [MutantStatus.KILLED])

    def test_the_block_whose_other_mutants_are_of_a_piece_another_part_runs_is_not_counted(
        self,
    ) -> None:
        for reason, expected in (
            ("Removed by mutate filter", MutantStatus.IGNORED),
            ("Removed by block already covered filter", MutantStatus.KILLED),
        ):
            with self.subTest(reason):
                away = {**statement("Ignored"), "statusReason": reason}

                self.assertEqual(self.read(block("Killed"), away)[0], expected)

    def test_the_block_with_a_mutant_of_another_part_and_one_that_ran_counts(self) -> None:
        away = {**argument(), "statusReason": "Removed by mutate filter"}

        found = self.read(block("Survived"), statement("Killed"), away)

        self.assertEqual(found[0], MutantStatus.SURVIVED)

    def test_the_block_whose_argument_does_not_compile_counts(self) -> None:
        found = self.read(block("Killed"), argument("CompileError"))

        self.assertEqual(found[0], MutantStatus.KILLED)

    def test_the_argument_outside_the_block_says_nothing_about_it(self) -> None:
        empty = mutation("Block removal", "(a)", "Survived")

        self.assertEqual(self.read(empty, argument())[0], MutantStatus.SURVIVED)

    def test_only_the_removal_of_a_block_is_left_out_with_the_argument(self) -> None:
        found = self.read(statement("Survived"), argument())

        self.assertEqual(found, [MutantStatus.SURVIVED, MutantStatus.IGNORED])

    def test_a_block_stryker_ignored_or_could_not_compile_keeps_its_status(self) -> None:
        self.assertEqual(self.read(block("Ignored"), argument("Killed"))[0], MutantStatus.IGNORED)
        self.assertEqual(self.read(block("CompileError"), argument())[0], MutantStatus.NOT_COUNTED)


if __name__ == "__main__":
    unittest.main()
