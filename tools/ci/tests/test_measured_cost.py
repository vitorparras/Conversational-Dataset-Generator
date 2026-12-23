"""Tests for the weight a member takes from the time its mutants took (#1414)."""

from __future__ import annotations

import itertools
import unittest
from unittest import mock

from ci.mutation import measured_cost, mutation_core
from ci.mutation.measured_cost import MEASURED, TOKEN_SECONDS, measured
from ci.mutation.mutation_cost import Cost
from ci.mutation.mutation_members import slices
from ci.shared import areas_doc

from . import fakes

TEXT = "class A\n{\n    int B(\n        int c) => c + 1;\n\n    int D() => B(2);\n}\n"
FILE = "Core.X/A.cs"
AREA = "Core.Persistence.Content"


class MeasuredWeightTests(unittest.TestCase):
    def weights(self, table: dict[str, int], file: str = FILE) -> list[int]:
        with mock.patch.object(measured_cost, "MEASURED", {FILE: table}):
            return measured(TEXT, slices(TEXT), file)

    def test_a_member_of_the_table_weighs_its_time_and_another_its_tokens(self) -> None:
        tokens = [w for _, _, w in slices(TEXT)]

        found = self.weights({"int B( int c)": 300})

        self.assertEqual(found, [round(300 / TOKEN_SECONDS), *tokens[1:]])

    def test_a_file_out_of_the_table_weighs_its_tokens(self) -> None:
        found = self.weights({"int B( int c)": 300}, "Core.Y/A.cs")

        self.assertEqual(found, [w for _, _, w in slices(TEXT)])

    def test_the_time_does_not_change_what_stryker_does_with_the_slice(self) -> None:
        cut = ((0, len(TEXT), Cost(7, suite=True, once=True)),)

        with mock.patch.object(measured_cost, "MEASURED", {FILE: {"int D()": 60}}):
            (found,) = measured(TEXT, cut, FILE)

        assert isinstance(found, Cost)
        self.assertEqual(
            (int(found), found.suite, found.inert, found.once), (100, True, False, True)
        )

    def test_each_member_of_the_table_is_one_slice_of_the_content_area(self) -> None:
        root = fakes.CI.parents[1]
        table = areas_doc.read_areas(root).areas
        area = next(a for a in table if a.prefix == AREA)
        core = mutation_core.whole(root, area, table)
        assert core is not None
        beyond = itertools.count(10**6)
        seconds = {f: {member: next(beyond) for member in held} for f, held in MEASURED.items()}

        with mock.patch.object(measured_cost, "MEASURED", seconds):
            found = [piece.weight for piece in mutation_core.pieces(root, core)]

        expected = [round(s / TOKEN_SECONDS) for held in seconds.values() for s in held.values()]
        self.assertEqual(sorted(w for w in found if w > 10**6), expected)


if __name__ == "__main__":
    unittest.main()
