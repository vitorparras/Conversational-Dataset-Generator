"""Tests for test_architecture: the canaries alone, empty run, failure, coverage, dotnet log."""

from __future__ import annotations

import os
import re
import tempfile
import unittest
from collections.abc import Sequence
from itertools import pairwise
from pathlib import Path
from xml.etree import ElementTree

from steps import test_architecture
from steps.common import CommandOutcome, StepResult

from . import support

REPOSITORY = support.VERIFY_CODE.parents[1]
WORKFLOW = REPOSITORY / ".github" / "workflows" / "verify-code.yml"
ARCHITECTURE = "Core.Tests.Architecture"
SILENT = f"o projeto de teste {ARCHITECTURE} não executou nenhum teste"
# the MSBuild property the core leg without database passes to leave the project out
APART = "ArchitectureRunsApart"


class TestArchitectureTests(unittest.TestCase):
    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        self.root = Path(self._tmp.name)
        support.write(self.root, test_architecture.PROJECT, "<Project />")
        self.results = self.root / ".verify-code" / test_architecture.CANARIES_RESULTS

    def run_step(self, files: dict[str, str], ok: bool = True) -> StepResult:
        runner = support.FakeRunner(CommandOutcome(ok, "dotnet output"), files, self.results)
        return test_architecture.run_canaries(support.context(self.root, runner))

    def test_the_command_runs_only_the_canaries_with_coverage_and_trx(self) -> None:
        runner = support.FakeRunner(CommandOutcome(True, ""), {}, self.results)

        test_architecture.run_canaries(support.context(self.root, runner))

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
                "--filter-trait",
                "Category=BuildCanary",
                "--filter-trait",
                "Category=ProductionCanary",
                "--results-directory",
                str(self.results),
            ],
            runner.commands[0],
        )

    def test_a_missing_project_fails(self) -> None:
        (self.root / test_architecture.PROJECT).unlink()

        result = self.run_step({})

        self.assertFalse(result.ok)
        self.assertEqual("test_build_canaries", result.name)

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
        self.assertIn("1 teste(s) falharam em test_build_canaries", result.details)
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
        self.assertEqual("test_build_canaries", result.name)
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
        self.results = self.root / ".verify-code" / test_architecture.CANARIES_RESULTS

    def files(self, failed: int = 0) -> dict[str, str]:
        return {
            "a.trx": support.trx(ARCHITECTURE, 3, failed),
            "x.cobertura.xml": "<coverage />",
            test_architecture.DOTNET_LOG: self.LOG,
        }

    def run_step(self, files: dict[str, str], ok: bool = True) -> StepResult:
        runner = support.FakeRunner(CommandOutcome(ok, "dotnet output"), files, self.results)
        return test_architecture.run_canaries(support.context(self.root, runner))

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
        self.assertIn("1 teste(s) falharam em test_build_canaries", result.details)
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

        test_architecture.run_canaries(support.context(self.root, runner))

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
    """The property the core leg without database passes is the one the project file reads to
    leave the solution."""

    MARKS = ("IsTestProject", "IsTestingPlatformApplication")

    def groups(self, on_the_property: bool) -> list[ElementTree.Element]:
        root = ElementTree.parse(REPOSITORY / test_architecture.PROJECT).getroot()
        condition = f"'$({APART})' == 'true'"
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

    def test_the_suite_and_its_canaries_run_in_legs_of_their_own(self) -> None:
        text = WORKFLOW.read_text(encoding="utf-8")
        job = support.workflow_job(text, "core_tests")

        suite = f"dotnet test --project {test_architecture.PROJECT}\n"
        canaries = 'verify.py ${BASE:+--base "$BASE"} --step test_build_canaries\n'

        self.assertEqual("arquitetura", self.leg_of(job, suite))
        self.assertEqual("canários", self.leg_of(job, canaries))
        self.assertIn("github.event_name == 'pull_request' && format('origin/{0}'", job)
        dotnet = support.workflow_job(text, "dotnet")
        self.assertNotIn(test_architecture.PROJECT, dotnet)
        self.assertNotIn(test_architecture.CANARIES_NAME, dotnet)

    @staticmethod
    def leg_of(job: str, command: str) -> str | None:
        """The matrix part in the `if:` of the workflow step that runs ``command``."""
        at = job.index(command)
        step = job[job.rindex("- name:", 0, at) : at]
        found = re.search(r"matrix\.part == '([^']+)'", step)
        return found[1] if found else None


class DiffRunner:
    """Answers `git diff` with the given paths (or a failure) and `dotnet` with success."""

    def __init__(self, paths: Sequence[str] | None) -> None:
        self.paths = paths
        self.commands: list[list[str]] = []

    def __call__(self, command: Sequence[str], cwd: Path) -> CommandOutcome:
        self.commands.append(list(command))
        if command[0] == "git":
            return CommandOutcome(self.paths is not None, "\n".join(self.paths or ()))
        return CommandOutcome(True, "")


class BuildCanaryTests(unittest.TestCase):
    """The canaries run in `test_build_canaries`, apart from the rest of the suite. The ones over
    production (`Category=ProductionCanary`) always run; the build canaries
    (`Category=BuildCanary`) are dispensed when a pull request's diff reaches no file a build reads:
    the build files, the architecture tests, their fixtures and the rule that dispenses them."""

    REACHING = (
        ".editorconfig",
        "core/Directory.Build.props",
        "core/tests/Directory.Build.props",
        "core/Directory.Packages.props",
        "core/BannedSymbols.txt",
        "core/src/Core.Platform/Core.Platform.csproj",
        "core/src/Core.Host/Build.targets",
        "global.json",
        "core/nuget.config",
        "core/src/Core.Host/Core.Host.rsp",
        "core/.globalconfig",
        "core/tests/Core.Tests.Architecture/CodeRules/CanaryRun.cs",
        "core/tests/fixtures/code-rules/logging-invocation/Untouched/App/Program.cs",
        "tools/verify-code/steps/test_architecture.py",
        ".github/workflows/verify-code.yml",
    )
    CODE = "core/src/Core.Platform/Logging/Log.cs"
    DISPENSED = "canários de build dispensados: o diff não alcança arquivo que o build lê"
    BUILD = "Category=BuildCanary"
    PRODUCTION = "Category=ProductionCanary"

    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        self.root = Path(self._tmp.name)
        support.write(self.root, test_architecture.PROJECT, "<Project />")

    def run_canaries(
        self, paths: Sequence[str] | None, base: str | None = "origin/main"
    ) -> tuple[StepResult, list[str]]:
        runner = DiffRunner(paths)
        result = test_architecture.run_canaries(support.context(self.root, runner, base))
        commands = [c for c in runner.commands if c[0] == "dotnet"]
        self.assertEqual(1, len(commands))
        results = str(self.root / ".verify-code" / "build-canaries")
        self.assertTrue(self.pair(commands[0], "--results-directory", results))
        return result, commands[0]

    @staticmethod
    def pair(command: list[str], flag: str, value: str) -> bool:
        return (flag, value) in pairwise(command)

    def runs_every_canary(self, command: list[str]) -> None:
        self.assertTrue(self.pair(command, "--filter-trait", self.BUILD))
        self.assertTrue(self.pair(command, "--filter-trait", self.PRODUCTION))

    def test_a_pull_request_that_changes_only_code_runs_only_the_production_canaries(
        self,
    ) -> None:
        result, command = self.run_canaries([self.CODE, "docs/x.md"])

        self.assertTrue(self.pair(command, "--filter-trait", self.PRODUCTION))
        self.assertNotIn(self.BUILD, command)
        self.assertIn(self.DISPENSED, result.details)

    def test_each_file_a_build_reads_runs_every_canary(self) -> None:
        for path in self.REACHING:
            with self.subTest(path=path):
                _, command = self.run_canaries([self.CODE, path])

                self.runs_every_canary(command)

    def test_without_a_base_every_canary_runs(self) -> None:
        result, command = self.run_canaries([], base=None)

        self.runs_every_canary(command)
        self.assertNotIn(self.DISPENSED, result.details)

    def test_a_diff_that_cannot_be_read_runs_every_canary(self) -> None:
        _, command = self.run_canaries(None)

        self.runs_every_canary(command)


BUILD_MARK = '[Trait("Category", "BuildCanary")]'
# what reads production: its projects, a compiler invocation of one, the module graph over them
READS_PRODUCTION = re.compile(
    r"SourceTree\.ProductionProject|CompilerInvocation\.Of\(|ModuleGraph\.Invocations\("
)
METHOD_END = "\n    }\n"


def build_canaries_reading_production(source: str) -> list[str]:
    """The first line of each span marked `BuildCanary` that reads production: the whole file when
    the class is marked, else the marked method up to its closing brace.

    shortcut: reads only the span's own text, so production reached through a field or helper
    escapes; widen to the helpers it calls if a canary starts hiding production behind one."""
    found: list[int] = []
    for mark in re.finditer(re.escape(BUILD_MARK), source):
        on_class = re.match(
            r"\s*(public |internal )?(sealed |static )*class ", source[mark.end() :]
        )
        end = len(source) if on_class else source.find(METHOD_END, mark.end())
        span = source[mark.start() : len(source) if end < 0 else end]
        if READS_PRODUCTION.search(span):
            found.append(source[: mark.start()].count("\n") + 1)
    return [f"linha {line}" for line in found]


class ProductionCanaryGuardTests(unittest.TestCase):
    """A build canary is dispensed on a pull request that changes only code, so none reads
    production: those are marked `ProductionCanary` and always run."""

    ARCHITECTURE_TESTS = REPOSITORY / "core" / "tests" / ARCHITECTURE

    def test_no_build_canary_of_the_architecture_tests_reads_production(self) -> None:
        offenders = {
            str(path.relative_to(self.ARCHITECTURE_TESTS)): lines
            for path in self.ARCHITECTURE_TESTS.rglob("*.cs")
            if "bin" not in path.parts and "obj" not in path.parts
            for lines in [build_canaries_reading_production(path.read_text(encoding="utf-8"))]
            if lines
        }

        self.assertEqual({}, offenders)

    def test_a_marked_method_that_compiles_a_production_project_is_found(self) -> None:
        source = (
            "public sealed class T\n{\n    [Fact]\n    " + BUILD_MARK + "\n    public void A()\n"
            "    {\n        var i = CompilerInvocation.Of(SourceTree.ProductionProject(n).Path);\n"
            "    }\n\n    [Fact]\n    " + BUILD_MARK + "\n    public void B()\n    {\n"
            '        var i = CompilerInvocation.OfFixture("f", "App");\n    }\n}\n'
        )

        self.assertEqual(["linha 4"], build_canaries_reading_production(source))

    def test_a_marked_class_that_reads_production_anywhere_is_found(self) -> None:
        source = (
            BUILD_MARK + "\npublic sealed class T\n{\n    [Fact]\n    public void A() { }\n\n"
            "    private static object P => SourceTree.ProductionProjects();\n}\n"
        )

        self.assertEqual(["linha 1"], build_canaries_reading_production(source))
