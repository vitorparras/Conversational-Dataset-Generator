"""Tests for test_core: the verdict on the TRX and Cobertura reports a test run wrote."""

from __future__ import annotations

import os
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

from steps import test_core
from steps.common import CommandOutcome, StepResult, run_process

from . import support

NAME = "test_build_canaries"
PROJECTS = ("Alpha.Tests", "Beta.Tests")


class TestCoreTests(unittest.TestCase):
    START = "2026-11-30T10:00:00.0000000+00:00"
    FINISH = "2026-11-30T10:00:12.5000000+00:00"

    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        self.root = Path(self._tmp.name)
        self.results = self.root / ".verify-code" / "results"
        self.results.mkdir(parents=True)

    def conclude(self, files: dict[str, str], ok: bool = True) -> StepResult:
        """The verdict on ``files`` written to the results folder, as a run would leave them."""
        for name, content in files.items():
            support.write(self.results, name, content)
        return test_core.conclude(self.results, PROJECTS, CommandOutcome(ok, "dotnet output"), NAME)

    def test_child_process_receives_the_telemetry_opt_out(self) -> None:
        script = "import os; print(os.environ['DOTNET_CLI_TELEMETRY_OPTOUT'])"

        outcome = run_process([sys.executable, "-c", script], self.root)

        self.assertTrue(outcome.ok, outcome.text)
        self.assertEqual(outcome.text.strip(), "1")

    def test_no_report_written_fails_instead_of_passing_empty(self) -> None:
        result = self.conclude({})

        self.assertFalse(result.ok)
        self.assertIn(
            "nenhum relatório de teste foi escrito: o passo não passa vazio", result.details
        )

    def test_project_that_executed_no_test_fails_by_name(self) -> None:
        files = {
            "a.trx": support.trx("Alpha.Tests", 3, 0),
            "b.trx": support.trx("Beta.Tests", 0, 0),
        }

        result = self.conclude(files)

        self.assertFalse(result.ok)
        self.assertIn("o projeto de teste Beta.Tests não executou nenhum teste", result.details)

    def test_a_library_that_is_no_test_project_is_not_one(self) -> None:
        support.write(
            self.root,
            "core/tests/Support/Support.csproj",
            "<Project><PropertyGroup><IsTestProject>false</IsTestProject></PropertyGroup></Project>",
        )

        library = self.root / "core/tests/Support/Support.csproj"
        self.assertFalse(test_core.is_test_project(library))
        self.assertTrue(test_core.is_test_project(self.root / "core/tests/Alpha/Alpha.csproj"))

    def test_a_failed_test_fails_the_step(self) -> None:
        files = {
            "a.trx": support.trx("Alpha.Tests", 3, 1),
            "b.trx": support.trx("Beta.Tests", 2, 0),
        }

        result = self.conclude(files, ok=False)

        self.assertFalse(result.ok)
        self.assertIn("1 teste(s) falharam em test_build_canaries", result.details)

    def test_a_failed_test_is_named_with_the_first_line_of_its_message_and_the_rest_follows(
        self,
    ) -> None:
        files = {
            "a.trx": support.trx_failing(
                "Alpha.Tests", 3, "Ns.Classe.Metodo", "Esperado 1\nmas foi 2\n  em x.cs:9"
            ),
            "b.trx": support.trx("Beta.Tests", 2, 0),
        }

        result = self.conclude(files, ok=False)

        named = result.details.index("  Alpha.Tests: Ns.Classe.Metodo: Esperado 1")
        self.assertEqual(
            ("    | mas foi 2", "    |   em x.cs:9"), result.details[named + 1 : named + 3]
        )

    def test_the_whole_message_of_a_failed_test_reaches_the_report(self) -> None:
        message = "dotnet publish exited with 1: Killed\n" + "\n".join(
            f"line {number}" for number in range(1, 51)
        )
        files = {
            "a.trx": support.trx_failing("Alpha.Tests", 3, "Ns.Classe.Metodo", message),
            "b.trx": support.trx("Beta.Tests", 2, 0),
        }

        result = self.conclude(files, ok=False)

        self.assertIn(
            "  Alpha.Tests: Ns.Classe.Metodo: dotnet publish exited with 1: Killed", result.details
        )
        self.assertIn("    | line 1", result.details)
        self.assertIn("    | line 50", result.details)

    def test_a_message_longer_than_the_limit_keeps_its_end_and_says_how_much_was_left_out(
        self,
    ) -> None:
        total = test_core.MESSAGE_LINES + 15
        message = "headline\n" + "\n".join(f"line {number}" for number in range(1, total + 1))
        files = {
            "a.trx": support.trx_failing("Alpha.Tests", 3, "Ns.Classe.Metodo", message),
            "b.trx": support.trx("Beta.Tests", 2, 0),
        }

        result = self.conclude(files, ok=False)

        self.assertIn("    | (15 linha(s) anteriores omitidas)", result.details)
        self.assertNotIn("    | line 15", result.details)
        self.assertIn("    | line 16", result.details)
        self.assertIn(f"    | line {total}", result.details)

    def test_a_failed_test_without_message_is_still_named(self) -> None:
        files = {
            "a.trx": support.trx_failing("Alpha.Tests", 3, "Ns.Classe.Metodo", ""),
            "b.trx": support.trx("Beta.Tests", 2, 0),
        }

        result = self.conclude(files, ok=False)

        self.assertIn("  Alpha.Tests: Ns.Classe.Metodo: sem mensagem", result.details)

    def test_every_project_ran_and_coverage_was_written_passes(self) -> None:
        files = {
            "a.trx": support.trx("Alpha.Tests", 3, 0),
            "b.trx": support.trx("Beta.Tests", 2, 0),
            "x.cobertura.xml": "<coverage />",
        }

        result = self.conclude(files)

        self.assertTrue(result.ok, result.details)
        self.assertIn("5 testes executados em 2 projetos", result.details)

    def test_skipped_tests_are_reported_with_their_reason(self) -> None:
        files = {
            "a.trx": support.trx("Alpha.Tests", 3, 0, skipped="ZQX-MOTIVO"),
            "b.trx": support.trx("Beta.Tests", 2, 0),
            "x.cobertura.xml": "<coverage />",
        }

        result = self.conclude(files)

        self.assertTrue(result.ok, result.details)
        self.assertIn("Alpha.Tests: 1 teste(s) saltado(s) (ZQX-MOTIVO)", result.details)

    def test_skipped_tests_are_reported_when_the_step_fails(self) -> None:
        files = {
            "a.trx": support.trx("Alpha.Tests", 3, 1, skipped="ZQX-MOTIVO"),
            "b.trx": support.trx("Beta.Tests", 2, 0),
        }

        result = self.conclude(files, ok=False)

        self.assertFalse(result.ok)
        self.assertIn("Alpha.Tests: 1 teste(s) saltado(s) (ZQX-MOTIVO)", result.details)

    def test_no_skip_line_when_nothing_was_skipped(self) -> None:
        files = {
            "a.trx": support.trx("Alpha.Tests", 3, 0),
            "b.trx": support.trx("Beta.Tests", 2, 0),
            "x.cobertura.xml": "<coverage />",
        }

        result = self.conclude(files)

        self.assertEqual(
            result.details,
            ("5 testes executados em 2 projetos", f"vCPUs da máquina: {os.cpu_count()}"),
        )

    def test_each_project_says_when_it_ran_and_for_how_long(self) -> None:
        files = {
            "a.trx": support.trx_timed("Alpha.Tests", 3, self.START, self.FINISH),
            "b.trx": support.trx("Beta.Tests", 2, 0),
            "x.cobertura.xml": "<coverage />",
        }

        result = self.conclude(files, ok=False)

        self.assertFalse(result.ok)
        self.assertIn("  janela Alpha.Tests: 12.5s (10:00:00 a 10:00:12)", result.details)
        self.assertFalse(any("janela Beta.Tests" in line for line in result.details))

    def test_a_window_with_a_time_that_does_not_read_is_left_out(self) -> None:
        files = {
            "a.trx": support.trx_timed("Alpha.Tests", 3, "ontem", self.FINISH),
            "b.trx": support.trx("Beta.Tests", 2, 0),
            "x.cobertura.xml": "<coverage />",
        }

        result = self.conclude(files)

        self.assertTrue(result.ok, result.details)
        self.assertFalse(any("janela" in line for line in result.details))

    def test_the_number_of_processors_is_shown(self) -> None:
        files = {
            "a.trx": support.trx("Alpha.Tests", 3, 0),
            "b.trx": support.trx("Beta.Tests", 2, 0),
            "x.cobertura.xml": "<coverage />",
        }

        with mock.patch("os.cpu_count", return_value=4):
            result = self.conclude(files)

        self.assertIn("vCPUs da máquina: 4", result.details)

    def test_missing_coverage_report_fails(self) -> None:
        files = {
            "a.trx": support.trx("Alpha.Tests", 3, 0),
            "b.trx": support.trx("Beta.Tests", 2, 0),
        }

        result = self.conclude(files)

        self.assertFalse(result.ok)
        self.assertIn("nenhum relatório de cobertura Cobertura foi escrito", result.details)

    def test_dotnet_test_error_without_failed_test_still_fails(self) -> None:
        files = {
            "a.trx": support.trx("Alpha.Tests", 3, 0),
            "b.trx": support.trx("Beta.Tests", 2, 0),
            "x.cobertura.xml": "<coverage />",
        }

        result = self.conclude(files, ok=False)

        self.assertFalse(result.ok)
        self.assertIn("terminou com erro", result.details[0])
