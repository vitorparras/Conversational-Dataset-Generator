"""Tests for test_core: environment, empty run, silent project, failure, skips, coverage, apart."""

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


class TestCoreTests(unittest.TestCase):
    START = "2026-11-30T10:00:00.0000000+00:00"
    FINISH = "2026-11-30T10:00:12.5000000+00:00"

    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        self.root = Path(self._tmp.name)
        support.write(self.root, test_core.SOLUTION, support.SOLUTION_WITH_TESTS)
        self.results = self.root / ".verify-code" / test_core.RESULTS

    def runner(self, files: dict[str, str], ok: bool = True) -> support.FakeRunner:
        return support.FakeRunner(CommandOutcome(ok, "dotnet output"), files, self.results)

    def test_child_process_receives_the_telemetry_opt_out(self) -> None:
        script = "import os; print(os.environ['DOTNET_CLI_TELEMETRY_OPTOUT'])"

        outcome = run_process([sys.executable, "-c", script], self.root)

        self.assertTrue(outcome.ok, outcome.text)
        self.assertEqual(outcome.text.strip(), "1")

    def test_missing_solution_fails(self) -> None:
        (self.root / test_core.SOLUTION).unlink()

        result = test_core.run(support.context(self.root, self.runner({})))

        self.assertFalse(result.ok)
        self.assertIn("não há suíte", result.details[0])

    def test_no_report_written_fails_instead_of_passing_empty(self) -> None:
        result = test_core.run(support.context(self.root, self.runner({})))

        self.assertFalse(result.ok)
        self.assertIn(
            "nenhum relatório de teste foi escrito: o passo não passa vazio", result.details
        )

    def test_project_that_executed_no_test_fails_by_name(self) -> None:
        files = {
            "a.trx": support.trx("Alpha.Tests", 3, 0),
            "b.trx": support.trx("Beta.Tests", 0, 0),
        }

        result = test_core.run(support.context(self.root, self.runner(files)))

        self.assertFalse(result.ok)
        self.assertIn("o projeto de teste Beta.Tests não executou nenhum teste", result.details)

    def test_a_library_that_is_no_test_project_is_not_asked_to_run_tests(self) -> None:
        solution = self.root / test_core.SOLUTION
        solution.write_text(
            solution.read_text(encoding="utf-8").replace(
                "</Solution>", '  <Project Path="tests/Support/Support.csproj" />\n</Solution>'
            ),
            encoding="utf-8",
        )
        support.write(
            self.root,
            "core/tests/Support/Support.csproj",
            "<Project><PropertyGroup><IsTestProject>false</IsTestProject></PropertyGroup></Project>",
        )
        files = {
            "a.trx": support.trx("Alpha.Tests", 3, 0),
            "b.trx": support.trx("Beta.Tests", 2, 0),
            "c.cobertura.xml": "<coverage/>",
        }

        result = test_core.run(support.context(self.root, self.runner(files)))

        self.assertTrue(result.ok, result.details)

    def test_a_failed_test_fails_the_step(self) -> None:
        files = {
            "a.trx": support.trx("Alpha.Tests", 3, 1),
            "b.trx": support.trx("Beta.Tests", 2, 0),
        }

        result = test_core.run(support.context(self.root, self.runner(files, ok=False)))

        self.assertFalse(result.ok)
        self.assertIn("1 teste(s) falharam em test_core", result.details)

    def test_a_failed_test_is_named_with_the_first_line_of_its_message_and_the_rest_follows(
        self,
    ) -> None:
        files = {
            "a.trx": support.trx_failing(
                "Alpha.Tests", 3, "Ns.Classe.Metodo", "Esperado 1\nmas foi 2\n  em x.cs:9"
            ),
            "b.trx": support.trx("Beta.Tests", 2, 0),
        }

        result = test_core.run(support.context(self.root, self.runner(files, ok=False)))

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

        result = test_core.run(support.context(self.root, self.runner(files, ok=False)))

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

        result = test_core.run(support.context(self.root, self.runner(files, ok=False)))

        self.assertIn("    | (15 linha(s) anteriores omitidas)", result.details)
        self.assertNotIn("    | line 15", result.details)
        self.assertIn("    | line 16", result.details)
        self.assertIn(f"    | line {total}", result.details)

    def test_a_failed_test_without_message_is_still_named(self) -> None:
        files = {
            "a.trx": support.trx_failing("Alpha.Tests", 3, "Ns.Classe.Metodo", ""),
            "b.trx": support.trx("Beta.Tests", 2, 0),
        }

        result = test_core.run(support.context(self.root, self.runner(files, ok=False)))

        self.assertIn("  Alpha.Tests: Ns.Classe.Metodo: sem mensagem", result.details)

    def test_every_project_ran_and_coverage_was_written_passes(self) -> None:
        files = {
            "a.trx": support.trx("Alpha.Tests", 3, 0),
            "b.trx": support.trx("Beta.Tests", 2, 0),
            "x.cobertura.xml": "<coverage />",
        }

        result = test_core.run(support.context(self.root, self.runner(files)))

        self.assertTrue(result.ok, result.details)
        self.assertIn("5 testes executados em 2 projetos", result.details)

    def test_skipped_tests_are_reported_with_their_reason(self) -> None:
        files = {
            "a.trx": support.trx("Alpha.Tests", 3, 0, skipped="ZQX-MOTIVO"),
            "b.trx": support.trx("Beta.Tests", 2, 0),
            "x.cobertura.xml": "<coverage />",
        }

        result = test_core.run(support.context(self.root, self.runner(files)))

        self.assertTrue(result.ok, result.details)
        self.assertIn("Alpha.Tests: 1 teste(s) saltado(s) (ZQX-MOTIVO)", result.details)

    def test_skipped_tests_are_reported_when_the_step_fails(self) -> None:
        files = {
            "a.trx": support.trx("Alpha.Tests", 3, 1, skipped="ZQX-MOTIVO"),
            "b.trx": support.trx("Beta.Tests", 2, 0),
        }

        result = test_core.run(support.context(self.root, self.runner(files, ok=False)))

        self.assertFalse(result.ok)
        self.assertIn("Alpha.Tests: 1 teste(s) saltado(s) (ZQX-MOTIVO)", result.details)

    def test_no_skip_line_when_nothing_was_skipped(self) -> None:
        files = {
            "a.trx": support.trx("Alpha.Tests", 3, 0),
            "b.trx": support.trx("Beta.Tests", 2, 0),
            "x.cobertura.xml": "<coverage />",
        }

        result = test_core.run(support.context(self.root, self.runner(files)))

        self.assertEqual(
            result.details,
            ("5 testes executados em 2 projetos", f"vCPUs da máquina: {os.cpu_count()}"),
        )

    def test_the_solution_runs_without_the_architecture_project(self) -> None:
        runner = self.runner({})

        test_core.run(support.context(self.root, runner))

        self.assertIn("-p:ArchitectureRunsApart=true", runner.commands[0])

    def test_the_architecture_project_is_not_asked_to_run_here(self) -> None:
        self.list_architecture()
        files = {
            "a.trx": support.trx("Alpha.Tests", 3, 0),
            "b.trx": support.trx("Beta.Tests", 2, 0),
            "x.cobertura.xml": "<coverage />",
        }

        result = test_core.run(support.context(self.root, self.runner(files)))

        self.assertTrue(result.ok, result.details)
        self.assertEqual("5 testes executados em 2 projetos", result.details[0])

    def test_the_architecture_project_running_here_fails(self) -> None:
        self.list_architecture()
        files = {
            "a.trx": support.trx("Alpha.Tests", 3, 0),
            "b.trx": support.trx("Beta.Tests", 2, 0),
            "c.trx": support.trx("Core.Tests.Architecture", 4, 0),
            "x.cobertura.xml": "<coverage />",
        }

        result = test_core.run(support.context(self.root, self.runner(files)))

        self.assertFalse(result.ok)
        self.assertIn(
            "o Core.Tests.Architecture rodou no test_core: ele roda sozinho no test_architecture",
            result.details,
        )

    def list_architecture(self) -> None:
        solution = self.root / test_core.SOLUTION
        architecture = "tests/Core.Tests.Architecture/Core.Tests.Architecture.csproj"
        solution.write_text(
            solution.read_text(encoding="utf-8").replace(
                "</Solution>", f'  <Project Path="{architecture}" />\n</Solution>'
            ),
            encoding="utf-8",
        )

    def test_each_project_says_when_it_ran_and_for_how_long(self) -> None:
        files = {
            "a.trx": support.trx_timed("Alpha.Tests", 3, self.START, self.FINISH),
            "b.trx": support.trx("Beta.Tests", 2, 0),
            "x.cobertura.xml": "<coverage />",
        }

        result = test_core.run(support.context(self.root, self.runner(files, ok=False)))

        self.assertFalse(result.ok)
        self.assertIn("  janela Alpha.Tests: 12.5s (10:00:00 a 10:00:12)", result.details)
        self.assertFalse(any("janela Beta.Tests" in line for line in result.details))

    def test_a_window_with_a_time_that_does_not_read_is_left_out(self) -> None:
        files = {
            "a.trx": support.trx_timed("Alpha.Tests", 3, "ontem", self.FINISH),
            "b.trx": support.trx("Beta.Tests", 2, 0),
            "x.cobertura.xml": "<coverage />",
        }

        result = test_core.run(support.context(self.root, self.runner(files)))

        self.assertTrue(result.ok, result.details)
        self.assertFalse(any("janela" in line for line in result.details))

    def test_the_number_of_processors_is_shown(self) -> None:
        files = {
            "a.trx": support.trx("Alpha.Tests", 3, 0),
            "b.trx": support.trx("Beta.Tests", 2, 0),
            "x.cobertura.xml": "<coverage />",
        }

        with mock.patch("os.cpu_count", return_value=4):
            result = test_core.run(support.context(self.root, self.runner(files)))

        self.assertIn("vCPUs da máquina: 4", result.details)

    def test_missing_coverage_report_fails(self) -> None:
        files = {
            "a.trx": support.trx("Alpha.Tests", 3, 0),
            "b.trx": support.trx("Beta.Tests", 2, 0),
        }

        result = test_core.run(support.context(self.root, self.runner(files)))

        self.assertFalse(result.ok)
        self.assertIn("nenhum relatório de cobertura Cobertura foi escrito", result.details)

    def test_dotnet_test_error_without_failed_test_still_fails(self) -> None:
        files = {
            "a.trx": support.trx("Alpha.Tests", 3, 0),
            "b.trx": support.trx("Beta.Tests", 2, 0),
            "x.cobertura.xml": "<coverage />",
        }

        result = test_core.run(support.context(self.root, self.runner(files, ok=False)))

        self.assertFalse(result.ok)
        self.assertIn("terminou com erro", result.details[0])

    def test_results_of_an_earlier_run_do_not_count(self) -> None:
        self.results.mkdir(parents=True)
        (self.results / "old.trx").write_text(support.trx("Alpha.Tests", 9, 0), encoding="utf-8")

        result = test_core.run(support.context(self.root, self.runner({})))

        self.assertFalse(result.ok)
        self.assertIn(
            "nenhum relatório de teste foi escrito: o passo não passa vazio", result.details
        )

    def test_the_command_asks_for_cobertura_and_trx_reports(self) -> None:
        runner = self.runner({})

        test_core.run(support.context(self.root, runner))

        self.assertIn("--coverage-output-format", runner.commands[0])
        self.assertIn("--report-xunit-trx", runner.commands[0])

    def test_the_tests_that_start_the_real_service_are_left_out(self) -> None:
        runner = self.runner({})

        test_core.run(support.context(self.root, runner))

        command = runner.commands[0]
        index = command.index("--filter-not-trait")
        self.assertEqual("Category=RealService", command[index + 1])
        self.assertNotIn("--filter-trait", command)


DATABASE_TEST = (
    '[Trait("Category", "Database")]\npublic sealed class AlphaDatabaseTests\n'
    "{\n    [Fact]\n    public void Saves() { }\n}\n"
)
PLAIN_TEST = "public sealed class {0}\n{{\n    [Fact]\n    public void Adds() {{ }}\n}}\n"


class DatabasePartTests(unittest.TestCase):
    """`test_core` runs what needs no database, `test_core_database` the tests marked Database;
    each part asks to run only the projects that have tests of its own."""

    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        self.root = Path(self._tmp.name)
        support.write(self.root, test_core.SOLUTION, support.SOLUTION_WITH_TESTS)
        support.write(self.root, "core/tests/Alpha.Tests/Data/AlphaDatabaseTests.cs", DATABASE_TEST)
        support.write(self.root, "core/tests/Alpha.Tests/AlphaHelper.cs", "class AlphaHelper { }\n")
        support.write(
            self.root, "core/tests/Beta.Tests/BetaTests.cs", PLAIN_TEST.format("BetaTests")
        )

    def test_a_project_with_tests_with_and_without_database_is_asked_in_both_parts(self) -> None:
        support.write(
            self.root, "core/tests/Alpha.Tests/AlphaTests.cs", PLAIN_TEST.format("AlphaTests")
        )
        files = {"b.trx": support.trx("Beta.Tests", 2, 0), "x.cobertura.xml": "<coverage />"}

        for database in (False, True):
            with self.subTest(database=database):
                result, _ = self.run_part(database, files)

                silent = "o projeto de teste Alpha.Tests não executou nenhum teste"
                self.assertIn(silent, result.details)

    def test_a_marked_file_with_only_derived_test_attributes_is_asked_with_database(self) -> None:
        for attribute in ("DatabaseFact", "DatabaseTheory"):
            with self.subTest(attribute=attribute):
                marked = DATABASE_TEST.replace("[Fact]", f"[{attribute}]")
                support.write(
                    self.root, "core/tests/Alpha.Tests/Data/AlphaDatabaseTests.cs", marked
                )
                files = {
                    "b.trx": support.trx("Beta.Tests", 2, 0),
                    "x.cobertura.xml": "<coverage />",
                }

                result, _ = self.run_part(True, files)

                silent = "o projeto de teste Alpha.Tests não executou nenhum teste"
                self.assertIn(silent, result.details)

    def test_a_project_without_sources_to_read_is_still_asked_without_database(self) -> None:
        support.write(self.root, "core/tests/Beta.Tests/BetaTests.cs", "// moved\n")
        files = {"a.trx": support.trx("Alpha.Tests", 3, 0), "x.cobertura.xml": "<coverage />"}

        result, _ = self.run_part(False, files)

        self.assertIn("o projeto de teste Beta.Tests não executou nenhum teste", result.details)

    def run_part(self, database: bool, files: dict[str, str]) -> tuple[StepResult, list[str]]:
        folder = test_core.DATABASE_RESULTS if database else test_core.RESULTS
        runner = support.FakeRunner(
            CommandOutcome(True, "dotnet output"), files, self.root / ".verify-code" / folder
        )
        step = test_core.run_database if database else test_core.run
        return step(support.context(self.root, runner)), runner.commands[0]

    def test_the_part_without_database_leaves_out_the_tests_marked_database(self) -> None:
        _, command = self.run_part(False, {})

        excluded = [command[i + 1] for i, arg in enumerate(command) if arg == "--filter-not-trait"]
        self.assertEqual(["Category=RealService", "Category=Database"], excluded)
        self.assertNotIn("--filter-trait", command)

    def test_the_database_part_runs_only_the_tests_marked_database_without_the_real_service(
        self,
    ) -> None:
        _, command = self.run_part(True, {})

        self.assertEqual("Category=Database", command[command.index("--filter-trait") + 1])
        self.assertEqual("Category=RealService", command[command.index("--filter-not-trait") + 1])
        self.assertIn("-p:ArchitectureRunsApart=true", command)
        self.assertEqual(
            str(self.root / ".verify-code" / "core-database"),
            command[command.index("--results-directory") + 1],
        )

    def test_both_parts_accept_a_project_that_the_filter_leaves_with_no_test(self) -> None:
        for database in (False, True):
            with self.subTest(database=database):
                _, command = self.run_part(database, {})

                self.assertEqual("8", command[command.index("--ignore-exit-code") + 1])

    def test_the_database_part_asks_only_the_projects_with_database_tests(self) -> None:
        files = {"a.trx": support.trx("Alpha.Tests", 4, 0), "x.cobertura.xml": "<coverage />"}

        result, _ = self.run_part(True, files)

        self.assertTrue(result.ok, result.details)
        self.assertEqual("4 testes executados em 1 projetos", result.details[0])

    def test_a_project_with_database_tests_that_ran_none_in_the_database_part_fails(self) -> None:
        files = {"a.trx": support.trx("Alpha.Tests", 0, 0), "x.cobertura.xml": "<coverage />"}

        result, _ = self.run_part(True, files)

        self.assertFalse(result.ok)
        self.assertEqual("test_core_database", result.name)
        self.assertIn("o projeto de teste Alpha.Tests não executou nenhum teste", result.details)

    def test_the_part_without_database_asks_only_the_projects_with_no_database_test(self) -> None:
        files = {"b.trx": support.trx("Beta.Tests", 2, 0), "x.cobertura.xml": "<coverage />"}

        result, _ = self.run_part(False, files)

        self.assertTrue(result.ok, result.details)
        self.assertEqual("2 testes executados em 1 projetos", result.details[0])

    def test_a_project_with_no_database_test_that_ran_none_without_database_fails(self) -> None:
        files = {"a.trx": support.trx("Alpha.Tests", 3, 0), "x.cobertura.xml": "<coverage />"}

        result, _ = self.run_part(False, files)

        self.assertFalse(result.ok)
        self.assertIn("o projeto de teste Beta.Tests não executou nenhum teste", result.details)
