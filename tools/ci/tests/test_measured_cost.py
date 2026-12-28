"""Tests for the weight a member takes from the time its mutants took."""

from __future__ import annotations

import itertools
import unittest
from unittest import mock

from ci.mutation import measured_cost, mutation_core
from ci.mutation.measured_cost import MEASURED, TOKEN_SECONDS, UNLISTED, measured
from ci.mutation.mutation_cost import Cost
from ci.mutation.mutation_members import slices
from ci.shared import areas_doc

from . import fakes

TEXT = "class A\n{\n    int B(\n        int c) => c + 1;\n\n    int D() => B(2);\n}\n"
FILE = "Core.X/A.cs"
AREA = "Core.X"


class MeasuredWeightTests(unittest.TestCase):
    def weights(self, table: dict[str, int | tuple[int, ...]], area: str = AREA) -> list[list[int]]:
        with mock.patch.object(measured_cost, "MEASURED", {AREA: {FILE: table}}):
            return measured(TEXT, slices(TEXT), FILE, area)

    def test_a_member_of_the_table_weighs_its_time_and_another_its_tokens(self) -> None:
        tokens = [w for _, _, w in slices(TEXT)]

        found = self.weights({"int B( int c)": 300})

        self.assertEqual(found, [[round(300 / TOKEN_SECONDS)], *([w] for w in tokens[1:])])

    def test_a_member_with_the_time_of_each_piece_has_a_weight_for_each(self) -> None:
        found = self.weights({"int B( int c)": (6, 0, 60)})

        self.assertEqual(found[0], [10, 1, 100])

    def test_a_member_the_table_leaves_out_weighs_at_most_the_bound(self) -> None:
        bound = round(UNLISTED / TOKEN_SECONDS)
        cases = ((900, False, bound), (5, False, 5), (900, True, 900))
        for file, (weight, suite, expected) in itertools.product((FILE, "Core.X/New.cs"), cases):
            with (
                self.subTest(file=file, weight=weight, suite=suite),
                mock.patch.object(measured_cost, "MEASURED", {AREA: {FILE: {"none": 1}}}),
            ):
                cut = ((0, len(TEXT), Cost(weight, suite=suite)),)
                found = measured(TEXT, cut, file, AREA)

                self.assertEqual(found, [[expected]])

    def test_an_area_out_of_the_table_weighs_its_tokens(self) -> None:
        found = self.weights({"int B( int c)": 300}, "Core.Y")

        self.assertEqual(found, [[w] for _, _, w in slices(TEXT)])

    def test_the_time_does_not_change_what_stryker_does_with_the_slice(self) -> None:
        cut = ((0, len(TEXT), Cost(7, suite=True, once=True)),)

        with mock.patch.object(measured_cost, "MEASURED", {AREA: {FILE: {"int D()": 60}}}):
            ((found,),) = measured(TEXT, cut, FILE, AREA)

        assert isinstance(found, Cost)
        self.assertEqual(
            (int(found), found.suite, found.inert, found.once), (100, True, False, True)
        )

    def test_the_areas_cut_by_time_are_the_ones_of_the_decisions(self) -> None:
        self.assertEqual(
            set(MEASURED),
            {
                "Core.Ingestion",
                "Core.Persistence.Content",
                "Core.Persistence.Content.Exporting",
                "Core.Persistence.Ingestion",
                "Core.Persistence.People",
            },
        )

    def test_each_member_of_the_table_is_one_slice_of_the_areas_cut_by_time(self) -> None:
        root = fakes.CI.parents[1]
        table = areas_doc.read_areas(root).areas
        cores = [mutation_core.whole(root, a, table) for a in table if a.prefix in MEASURED]
        beyond = itertools.count(10**6)
        seconds = {
            area: {f: {member: next(beyond) for member in held} for f, held in files.items()}
            for area, files in MEASURED.items()
        }

        with mock.patch.object(measured_cost, "MEASURED", seconds):
            found = [p.weight for core in cores if core for p in mutation_core.pieces(root, core)]

        expected = [
            round(s / TOKEN_SECONDS)
            for files in seconds.values()
            for held in files.values()
            for s in held.values()
        ]
        self.assertEqual(sorted(w for w in found if w > 10**6), expected)


if __name__ == "__main__":
    unittest.main()
