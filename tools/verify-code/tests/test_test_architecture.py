"""Tests for test_architecture: the project alone, empty run, failure, coverage, dotnet log."""

from __future__ import annotations

import os
import tempfile
import unittest
from collections.abc import Sequence
from pathlib import Path
from xml.etree import ElementTree

from steps import test_architecture, test_core
from steps.common import CommandOutcome, StepResult

from . import support

REPOSITORY = support.VERIFY_CODE.parents[1]
WORKFLOW = REPOSITORY / ".github" / "workflows" / "verify-code.yml"
ARCHITECTURE = "Core.Tests.Architecture"
SILENT = f"o projeto de teste {ARCHITECTURE} não executou nenhum teste"


class TestArchitectureTests(unittest.TestCase):
    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        self.root = Path(self._tmp.name)
        support.write(self.root, test_architecture.PROJECT, "<Project />")
        self.results = self.root / ".verify-code" / test_architecture.RESULTS

    def run_step(self, files: dict[str, str], ok: bool = True) -> StepResult:
        runner = support.FakeRunner(CommandOutcome(ok, "dotnet output"), files, self.results)
        return test_architecture.run(support.context(self.root, runner))

    def test_the_command_runs_only_the_architecture_project_with_coverage_and_trx(self) -> None:
        runner = support.FakeRunner(CommandOutcome(True, ""), {}, self.results)

        test_architecture.run(support.context(self.root, runner))

        self.assertEqual(
            [
                "dotnet",
                "test",
                "--project",
                "core/tests/Core.Tests.Architecture/Core.Tests.Architecture.csproj",
                "--no-build",
                "--coverage",
                "--coverage-output-format",
                "cobertura",
                "--report-xunit-trx",
                "--filter-not-trait",
                "Category=RealService",
                "--results-directory",
                str(self.results),
            ],
            runner.commands[0],
        )

    def test_a_missing_project_fails(self) -> None:
        (self.root / test_architecture.PROJECT).unlink()

        result = self.run_step({})

        self.assertFalse(result.ok)
        self.assertEqual("test_architecture", result.name)

    def test_no_report_written_fails_instead_of_passing_empty(self) -> None:
        result = self.run_step({})

        self.assertFalse(result.ok)
        self.assertIn(
            "nenhum relatório de teste foi escrito: o passo não passa vazio", result.details
        )

    def test_a_run_that_executed_no_test_fails_by_name(self) -> None:
        files = {"a.trx": support.trx(ARCHITECTURE, 0, 0), "x.cobertura.xml": "<coverage />"}

        result = self.run_step(files)

        self.assertFalse(result.ok)
        self.assertIn(SILENT, result.details)

    def test_a_report_of_another_project_does_not_stand_for_the_architecture(self) -> None:
        files = {"a.trx": support.trx("Alpha.Tests", 5, 0), "x.cobertura.xml": "<coverage />"}

        result = self.run_step(files)

        self.assertFalse(result.ok)
        self.assertIn(SILENT, result.details)

    def test_a_failed_test_fails_by_name(self) -> None:
        files = {
            "a.trx": support.trx_failing(ARCHITECTURE, 4, "Regra.Quebrada", "esperado 1"),
            "x.cobertura.xml": "<coverage />",
        }

        result = self.run_step(files, ok=False)

        self.assertFalse(result.ok)
        self.assertIn("1 teste(s) falharam em test_architecture", result.details)
        self.assertIn(f"  {ARCHITECTURE}: Regra.Quebrada: esperado 1", result.details)

    def test_dotnet_error_without_failed_test_still_fails(self) -> None:
        files = {"a.trx": support.trx(ARCHITECTURE, 4, 0), "x.cobertura.xml": "<coverage />"}

        result = self.run_step(files, ok=False)

        self.assertFalse(result.ok)
        self.assertIn("`dotnet test` terminou com erro sem teste reprovado", result.details)

    def test_missing_coverage_report_fails(self) -> None:
        result = self.run_step({"a.trx": support.trx(ARCHITECTURE, 4, 0)})

        self.assertFalse(result.ok)
        self.assertIn("nenhum relatório de cobertura Cobertura foi escrito", result.details)

    def test_a_clean_run_passes_with_the_count(self) -> None:
        files = {"a.trx": support.trx(ARCHITECTURE, 4, 0), "x.cobertura.xml": "<coverage />"}

        result = self.run_step(files)

        self.assertTrue(result.ok, result.details)
        self.assertEqual("test_architecture", result.name)
        self.assertEqual("4 testes executados em 1 projetos", result.details[0])

    def test_results_of_an_earlier_run_do_not_count(self) -> None:
        self.results.mkdir(parents=True)
        (self.results / "old.trx").write_text(support.trx(ARCHITECTURE, 9, 0), encoding="utf-8")

        result = self.run_step({})

        self.assertFalse(result.ok)


class ProcessSummaryTests(unittest.TestCase):
    # the first line is the one DotnetCommandLineTests (Core.Tests.Architecture) asserts
    LOG = (
        "[dotnet] msbuild App.csproj -t:Compile wait=1.5s run=2.0s\n"
        "ruído\n"
        "[dotnet] build Lib.csproj wait=0.5s run=1.0s e mais\n"
        "[dotnet] restore Core.Host.csproj wait=0.0s run=9.0s\n"
    )
    SUMMARY = (
        "dotnet do Core.Tests.Architecture: 2 processos, execução total 11.0s, "
        "espera total 1.5s, maior restore Core.Host.csproj 9.0s"
    )

    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        self.root = Path(self._tmp.name)
        support.write(self.root, test_architecture.PROJECT, "<Project />")
        self.results = self.root / ".verify-code" / test_architecture.RESULTS

    def files(self, failed: int = 0) -> dict[str, str]:
        return {
            "a.trx": support.trx(ARCHITECTURE, 3, failed),
            "x.cobertura.xml": "<coverage />",
            test_architecture.DOTNET_LOG: self.LOG,
        }

    def run_step(self, files: dict[str, str], ok: bool = True) -> StepResult:
        runner = support.FakeRunner(CommandOutcome(ok, "dotnet output"), files, self.results)
        return test_architecture.run(support.context(self.root, runner))

    def test_the_summary_lists_each_process_its_wait_and_run_the_longest_and_the_totals(
        self,
    ) -> None:
        result = self.run_step(self.files())

        self.assertTrue(result.ok, result.details)
        self.assertEqual(
            (
                "  msbuild App.csproj -t:Compile espera 1.5s execução 2.0s",
                "  restore Core.Host.csproj espera 0.0s execução 9.0s",
                self.SUMMARY,
            ),
            result.details[-3:],
        )

    def test_the_summary_is_printed_when_the_step_fails_too(self) -> None:
        result = self.run_step(self.files(failed=1), ok=False)

        self.assertFalse(result.ok)
        self.assertIn("1 teste(s) falharam em test_architecture", result.details)
        self.assertIn(self.SUMMARY, result.details)

    def test_a_run_that_logged_no_process_says_so(self) -> None:
        files = {k: v for k, v in self.files().items() if k != test_architecture.DOTNET_LOG}

        result = self.run_step(files)

        self.assertEqual(
            "dotnet do Core.Tests.Architecture: nenhum processo registrado", result.details[-1]
        )

    def test_the_command_gets_the_log_in_the_results_directory_and_the_environment_is_put_back(
        self,
    ) -> None:
        seen: list[str | None] = []

        def runner(command: Sequence[str], cwd: Path) -> CommandOutcome:
            seen.append(os.environ.get(test_architecture.DOTNET_LOG_VARIABLE))
            return CommandOutcome(True, "")

        test_architecture.run(support.context(self.root, runner))

        self.assertEqual([str(self.results / test_architecture.DOTNET_LOG)], seen)
        self.assertNotIn(test_architecture.DOTNET_LOG_VARIABLE, os.environ)

    def test_a_value_the_variable_had_before_is_put_back(self) -> None:
        os.environ[test_architecture.DOTNET_LOG_VARIABLE] = "antes"
        self.addCleanup(os.environ.pop, test_architecture.DOTNET_LOG_VARIABLE, None)

        self.run_step(self.files())

        self.assertEqual("antes", os.environ[test_architecture.DOTNET_LOG_VARIABLE])

    def test_the_tests_write_to_the_file_this_variable_names(self) -> None:
        command = REPOSITORY / "core/tests/Core.Tests.Architecture/CodeRules/DotnetCommand.cs"

        text = command.read_text(encoding="utf-8")

        self.assertIn(f'"{test_architecture.DOTNET_LOG_VARIABLE}"', text)


class ArchitectureApartTests(unittest.TestCase):
    """The property `test_core` passes is the one the project file reads to leave the solution."""

    MARKS = ("IsTestProject", "IsTestingPlatformApplication")

    def groups(self, on_the_property: bool) -> list[ElementTree.Element]:
        root = ElementTree.parse(REPOSITORY / test_architecture.PROJECT).getroot()
        condition = f"'$({test_core.ARCHITECTURE_APART})' == 'true'"
        return [
            group
            for group in root.iter("PropertyGroup")
            if (condition in group.get("Condition", "")) == on_the_property
        ]

    def test_the_property_turns_off_both_marks_that_make_a_test_module(self) -> None:
        groups = self.groups(on_the_property=True)

        self.assertEqual(1, len(groups))
        self.assertEqual(["false", "false"], [groups[0].findtext(mark) for mark in self.MARKS])

    def test_without_the_property_nothing_takes_the_project_out(self) -> None:
        groups = self.groups(on_the_property=False)

        marks = [e.tag for group in groups for e in group if e.tag in self.MARKS]

        self.assertEqual([], marks)

    def test_the_core_job_runs_the_step_right_after_test_core(self) -> None:
        job = support.workflow_job(WORKFLOW.read_text(encoding="utf-8"), "dotnet")

        self.assertIn("--step build_core test_core test_architecture\n", job)
