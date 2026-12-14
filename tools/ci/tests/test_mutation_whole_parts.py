"""Tests for the parts of the whole module, as the nightly run mutates it (decisão 0082): every part
the area file asks for, never more than slices, and a part with no mutant that counts."""

from __future__ import annotations

import json
import unittest

from ci.mutation import mutation
from ci.mutation.mutation_parts import Slice, portion
from ci.shared import areas_doc

from . import fakes
from .mutation_fixture import ToolRunner
from .mutation_samples import stryker_report
from .test_mutation_parts import CODE as ONE_SLICE
from .test_mutation_parts import LOGGING, PartsFixture

#: A file with code Stryker could mutate; ``class C {}`` holds none.
CODE = "class C { int f = 0; }\n"


def write(fixture: PartsFixture, name: str, text: str) -> None:
    fakes.write(fixture.root, f"core/src/Core.Platform/Logging/{name}.cs", text)


class WholeListTests(PartsFixture):
    def test_the_list_keeps_every_part_even_those_with_no_code(self) -> None:
        self.declare("4")
        write(self, "Alpha", CODE)

        names = mutation.jobs(self.root, self.area(), areas_doc.read_areas(self.root).areas)

        self.assertEqual(names, tuple(f"{LOGGING}@{n}/4" for n in range(1, 5)))


class PortionTests(unittest.TestCase):
    def every(self) -> list[Slice]:
        return [Slice(f"F{n}.cs", 0, 10, 10) for n in range(10)]

    def test_the_whole_area_runs_in_the_parts_its_file_asks_for(self) -> None:
        self.assertEqual(portion(4, self.every()), 4)

    def test_never_more_parts_than_slices(self) -> None:
        self.assertEqual(portion(48, self.every()), 10)

    def test_nothing_to_mutate_is_still_one_part(self) -> None:
        self.assertEqual(portion(4, []), 1)


class NightlyPartTests(PartsFixture):
    """A part of the whole module passes with no mutant that counts only when its slices hold no
    code or the report of Stryker lists some mutant."""

    def setUp(self) -> None:
        super().setUp()
        self.declare("5")
        write(self, "Alpha", ONE_SLICE)

    def test_a_part_with_no_code_to_mutate_passes_without_running_the_suite(self) -> None:
        tools = ToolRunner()

        result = self.run_step(tools, f"{LOGGING}@2/5")

        self.assertTrue(result.ok, result.details)
        self.assertIn("a suíte não roda", "\n".join(result.details))
        self.assertEqual(tools.commands, [])

    def test_a_part_whose_report_lists_only_mutants_out_of_the_share_passes(self) -> None:
        report = stryker_report(self.logging_file, "CompileError", "Ignored")

        result = self.run_step(ToolRunner(stryker=report), f"{LOGGING}@1/5")

        self.assertTrue(result.ok, result.details)
        self.assertIn("nenhum mutante da parte entra na conta", "\n".join(result.details))

    def test_a_part_whose_report_lists_no_mutant_fails(self) -> None:
        empty = json.dumps({"schemaVersion": "2", "files": {}})

        result = self.run_step(ToolRunner(stryker=empty), f"{LOGGING}@1/5")

        self.assertFalse(result.ok)
        self.assertIn("nenhum mutante gerado", "\n".join(result.details))
