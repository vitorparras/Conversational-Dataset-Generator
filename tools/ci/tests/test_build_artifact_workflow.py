"""Tests for the core built once: `build` packs it; the test legs, `tools`, `properties` and
`browser` only run it. `dotnet` measures the coverage the legs and `tools` wrote and fails if one
failed."""

from __future__ import annotations

import re
import unittest

from . import fakes

WORKFLOW = fakes.CI.parents[1] / ".github" / "workflows" / "verify-code.yml"
CACHE = "cache-dependency-path: core/**/packages.lock.json"
DOTNET_JOBS = (
    "build",
    "core_tests",
    "tools",
    "properties",
    "browser",
    "package",
    "offline_start",
)
CONSUMERS = ("properties", "browser", "core_tests", "tools")
SOLUTION_TESTS = "dotnet test core/Core.slnx --no-build"
ARCHITECTURE_TESTS = (
    "dotnet test --project core/tests/Core.Tests.Architecture/Core.Tests.Architecture.csproj"
)
LEGS = {
    "sem banco": SOLUTION_TESTS,
    "arquitetura": ARCHITECTURE_TESTS,
}
# what every `dotnet test` of a leg asks: both reports, and no project passing without a test run
REPORTS = (
    "--coverage --coverage-output-format cobertura --report-xunit-trx",
    "--zero-tests-policy strict",
)
RESULTS = {
    "sem banco": "core",
    "com banco": "core-database",
    "com banco, Core.Host": "core-database-host",
    "com banco, Core.Persistence.ServerGuarantees": "core-database-server-guarantees",
    "arquitetura": "architecture",
}
OTHER_WORKFLOWS = ("codeql.yml", "build-remoto.yml")


def job(name: str) -> str:
    return fakes.workflow_job(WORKFLOW.read_text(encoding="utf-8"), name)


def step(text: str, needle: str) -> str:
    """The first step of ``text`` with ``needle``, its blanks as one space, as the shell reads a
    folded `run`, and a space at the end, so an argument ends in a space."""
    steps = (" ".join(s.split()) + " " for s in text.split("\n      - "))
    return next(s for s in steps if needle in s)


class BuildArtifactWorkflowTests(unittest.TestCase):
    def test_every_job_with_the_dotnet_sdk_caches_the_packages_by_the_lock_files(self) -> None:
        for name in DOTNET_JOBS:
            with self.subTest(job=name):
                self.assertIn("cache: true", job(name))
                self.assertIn(CACHE, job(name))

    def test_the_other_workflows_that_restore_the_solution_cache_the_packages_too(self) -> None:
        for name in OTHER_WORKFLOWS:
            with self.subTest(workflow=name):
                text = (WORKFLOW.parent / name).read_text(encoding="utf-8")
                self.assertIn("cache: true", text)
                self.assertIn(CACHE, text)

    def test_the_build_job_restores_locked_builds_warnings_as_errors_and_packs_it(self) -> None:
        text = job("build")

        self.assertIn("dotnet restore core/Core.slnx --locked-mode --force\n", text)
        self.assertIn("dotnet build core/Core.slnx --no-restore -warnaserror\n", text)
        self.assertNotIn("tools/ci/", text)
        self.assertIn("Core.Host.Tests.Browser.csproj -c Release --no-restore", text)
        self.assertIn("name: build-nucleo", text)
        self.assertIn("if-no-files-found: error", text)

    def test_the_consumers_wait_for_the_build_and_download_it(self) -> None:
        for name in CONSUMERS:
            with self.subTest(job=name):
                text = job(name)
                self.assertIn("needs: [changes, build", text)
                self.assertIn("actions/download-artifact@", text)
                self.assertIn("name: build-nucleo", text)
                self.assertIn("tar -xf", text)

    def test_the_package_outlives_a_rerun_of_the_failed_jobs_a_few_days_later(self) -> None:
        self.assertIn("retention-days: 7", job("build"))

    def test_the_consumers_neither_restore_nor_build(self) -> None:
        for name in CONSUMERS:
            with self.subTest(job=name):
                text = job(name)
                self.assertNotIn("dotnet restore", text)
                self.assertNotIn("dotnet build", text)

    def test_the_browser_runs_the_release_build_without_building(self) -> None:
        text = job("browser")

        self.assertIn("-c Release --no-build", text)

    def test_the_mutation_matrix_is_left_as_it_was(self) -> None:
        self.assertNotIn("cache: true", job("mutation_module"))

    def test_each_leg_of_the_core_tests_runs_its_step_and_keeps_its_results(self) -> None:
        text = job("core_tests")

        self.assertIn("fail-fast: false", text)
        for part, command in LEGS.items():
            with self.subTest(part=part):
                self.assertIn(f"- part: {part}\n", text)
                self.assertIn(f"if: matrix.part == '{part}' ", step(text, command))
        upload = step(text, "actions/upload-artifact@")
        self.assertIn("if: ${{ !cancelled() }} ", upload)
        self.assertIn("name: testes-nucleo-${{ matrix.results }} ", upload)
        self.assertIn("path: .verify-code/${{ matrix.results }} ", upload)
        self.assertIn("    timeout-minutes: 30\n", text)
        self.assertNotIn("continue-on-error", text)
        for part, results in RESULTS.items():
            with self.subTest(part=part):
                self.assertIn(f"- part: {part}\n            results: {results}\n", text)
        self.assertEqual(len(RESULTS), text.count("- part: "), "a matriz tem perna a mais")

    def test_the_leg_without_database_tests_the_solution_but_architecture_and_service(
        self,
    ) -> None:
        text = job("core_tests")
        leg = step(text, SOLUTION_TESTS)

        for argument in (
            *REPORTS,
            "--filter-not-trait Category=RealService",
            "--filter-not-trait Category=Database",
            "-p:ArchitectureRunsApart=true",
            "--results-directory .verify-code/core ",
        ):
            with self.subTest(argument=argument):
                self.assertIn(argument, leg)
        reports = step(text, "core_test_reports.sh")
        self.assertIn("if: ${{ !cancelled() && matrix.part == 'sem banco' }} ", reports)
        self.assertIn("run: bash tools/ci/core_test_reports.sh .verify-code/core ", reports)

    def test_the_architecture_leg_tests_the_suite_and_checks_the_format(self) -> None:
        text = job("core_tests")
        leg = step(text, ARCHITECTURE_TESTS)
        format_step = step(text, "dotnet format")

        for argument in (
            *REPORTS,
            "--filter-not-trait Category=RealService",
            "--results-directory .verify-code/architecture ",
        ):
            with self.subTest(argument=argument):
                self.assertIn(argument, leg)
        base = "core/Core.slnx --verify-no-changes --no-restore"
        self.assertIn(f"dotnet format whitespace {base} dotnet format style {base} ", format_step)
        analyzers = f"dotnet format analyzers {base} --exclude core/tests "
        self.assertTrue(format_step.endswith(analyzers))
        self.assertIn("matrix.part == 'arquitetura'", format_step)
        self.assertIn("!cancelled()", format_step)

    def test_no_leg_lets_a_project_pass_by_its_exit_code_alone(self) -> None:
        for name in ("core_tests", "tools"):
            with self.subTest(job=name):
                self.assertNotIn("--ignore-exit-code", job(name))

    def test_dotnet_puts_the_reports_of_each_leg_where_the_coverage_reads_them(self) -> None:
        text = job("dotnet")

        self.assertIn("path: .verify-code\n", text)
        self.assertIn('mv "$d" ".verify-code/${d#.verify-code/testes-nucleo-}"', text)

    def test_the_database_legs_split_the_projects_by_the_same_names(self) -> None:
        text = job("core_tests")

        picks = re.findall(r"^ +pick: (.+)\n +project: (.+)$", text, re.MULTILINE)
        own = ["Core.Host.Tests", "Core.Persistence.ServerGuarantees.Tests"]
        self.assertEqual(picks, [("exceto", " ".join(own)), *(("apenas", name) for name in own)])
        leg = step(text, "core_tests_by_trait.sh")
        self.assertIn("if: matrix.pick env: ", leg)
        # the end of the step: nothing after the script may swallow its exit code
        run = (
            'run: bash tools/ci/core_tests_by_trait.sh Database ".verify-code/$RESULTS"'
            ' "$PICK" "$PROJECT" '
        )
        self.assertTrue(leg.endswith(run), leg)
        for name in ("results", "pick", "project"):
            with self.subTest(name=name):
                self.assertIn(f"{name.upper()}: ${{{{ matrix.{name} }}}} ", leg)

    def test_only_the_database_legs_build_the_database_image(self) -> None:
        text = job("core_tests")

        image = step(text, "./.github/actions/build-database-image")
        self.assertIn("if: matrix.pick uses: ", image)

    def test_dotnet_fails_unless_every_leg_passed_and_measures_their_coverage(self) -> None:
        text = job("dotnet")

        self.assertIn("RESULT: ${{ needs.core_tests.result }}", text)
        self.assertIn('[ "$RESULT" = success ]', text)
        self.assertIn("TOOLS: ${{ needs.tools.result }}", text)
        self.assertIn('[ "$TOOLS" = success ]', text)
        self.assertIn("pattern: testes-nucleo-*", text)
        self.assertNotIn("--step build_core", text)
        self.assertNotIn("format_core", text)
        self.assertLess(text.index("testes-nucleo-*"), text.index("tools/ci/floors.py"))

    def test_dotnet_waits_for_the_reports_but_not_for_the_build_it_does_not_run(self) -> None:
        text = job("dotnet")

        self.assertIn("    needs: [changes, core_tests, tools]\n", text)
        self.assertNotIn("build-nucleo", text)
        self.assertNotIn("dotnet build", text)

    def test_tools_keeps_its_reports_where_the_pattern_of_dotnet_finds_them(self) -> None:
        text = job("tools")

        tools = step(text, "tools/ci/tools_tests.py")

        self.assertIn(
            "run: bash tools/ci/core_tests_by_trait.sh RealService"
            " .verify-code/real-service algum ",
            step(text, "core_tests_by_trait.sh RealService"),
        )
        self.assertIn("if: ${{ !cancelled() }} ", tools)
        for results in ("real-service", "tools"):
            with self.subTest(results=results):
                upload = text[text.index(f"name: testes-nucleo-{results}\n") :]
                self.assertIn(f"path: .verify-code/{results}\n", upload)
