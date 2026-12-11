"""Tests for tools/ci/mutate.py: the matrix of the mutation and one job of it, with no executor."""

from __future__ import annotations

import contextlib
import io
import json
import unittest
from unittest import mock

from ci import mutate
from ci.mutation import mutation, mutation_diff
from ci.shared.areas_doc import read_areas
from ci.shared.common import StepResult, failed, passed

ROOT = mutate.ROOT


def run(*argv: str) -> tuple[int, str, str]:
    out, err = io.StringIO(), io.StringIO()
    with contextlib.redirect_stdout(out), contextlib.redirect_stderr(err):
        code = mutate.main(list(argv))
    return code, out.getvalue(), err.getvalue()


class ModulesTests(unittest.TestCase):
    def test_the_matrix_is_every_critical_module_of_the_areas_as_json(self) -> None:
        code, out, err = run("--modules")

        areas = [a for a in read_areas(ROOT).areas if a.critical]
        listed = [
            f"{a.prefix}@{n}/{a.parts}" if a.parts > 1 else a.prefix
            for a in areas
            for n in range(1, a.parts + 1)
        ]
        self.assertEqual((code, json.loads(out)), (0, listed))
        self.assertIn("todos os módulos", err)

    def test_areas_that_give_no_matrix_fail_printing_why(self) -> None:
        with mock.patch.object(mutation, "names", return_value=([], ["nenhum módulo crítico"])):
            code, out, _ = run("--modules")

        self.assertEqual((code, out.strip()), (1, "nenhum módulo crítico"))

    def test_with_a_base_only_the_modules_the_diff_reaches_with_the_reasons_apart(self) -> None:
        reached = (("Core.Boundary.Text",), ["`Core.Boundary.Text`: o diff muda T.cs"])
        with mock.patch.object(mutation_diff, "select", return_value=reached) as select:
            code, out, err = run("--modules", "--base", "origin/main")

        self.assertEqual((code, json.loads(out)), (0, ["Core.Boundary.Text"]))
        self.assertEqual(err.strip(), reached[1][0])
        self.assertEqual(select.call_args.args[0].base, "origin/main")


class ModuleTests(unittest.TestCase):
    def judged(self, result: StepResult, *argv: str) -> tuple[int, str, mock.MagicMock]:
        with mock.patch.object(mutation, "run", return_value=result) as step:
            code, out, _ = run(*argv)
        return code, out, step

    def test_the_job_mutates_the_module_it_names_against_the_base_it_gets(self) -> None:
        _, _, step = self.judged(passed("mutation"), "--module", "M@2/3", "--base", "origin/main")

        context = step.call_args.args[0]
        self.assertEqual((context.module, context.base), ("M@2/3", "origin/main"))
        self.assertEqual(context.root, ROOT)

    def test_survivors_over_the_limit_fail_and_the_report_keeps_their_lines(self) -> None:
        verdict = failed("mutation", "M: 3 de 10 sobrevivem", "sobrevivente: T.cs:4")

        code, out, _ = self.judged(verdict, "--module", "M")

        self.assertEqual(code, 1)
        lines = out.splitlines()
        self.assertTrue(lines[0].startswith("FALHA  mutation"))
        self.assertIn("       sobrevivente: T.cs:4", lines)
        self.assertIn("FALHOU — 1 de 1 passos reprovaram: mutation", out)

    def test_a_module_that_passes_exits_zero(self) -> None:
        code, out, _ = self.judged(passed("mutation", "M: 1 de 10 sobrevivem"), "--module", "M")

        self.assertEqual(code, 0)
        self.assertTrue(out.startswith("OK     mutation"))

    def test_a_defect_of_the_script_still_prints_a_readable_line_and_fails(self) -> None:
        with mock.patch.object(mutation, "run", side_effect=KeyError("x")):
            code, out, _ = run("--module", "M")

        self.assertEqual(code, 1)
        self.assertIn("ERRO — defeito da mutação: KeyError", out)

    def test_neither_the_matrix_nor_a_module_is_a_usage_error(self) -> None:
        with contextlib.redirect_stderr(io.StringIO()), self.assertRaises(SystemExit) as exit:
            mutate.main([])

        self.assertEqual(exit.exception.code, 2)


if __name__ == "__main__":
    unittest.main()
