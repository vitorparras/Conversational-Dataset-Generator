"""Tests for the core built once: `build` packs it; the test legs, `tools`, `properties` and
`browser` only run it. `dotnet` measures the coverage the legs and `tools` wrote and fails if one
failed."""

from __future__ import annotations

import unittest

from . import support

WORKFLOW = support.VERIFY_CODE.parents[1] / ".github" / "workflows" / "verify-code.yml"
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
    "com banco": "bash tools/ci/core_tests_by_trait.sh Database .verify-code/core-database ",
    "arquitetura": ARCHITECTURE_TESTS,
    "canários": "--step test_build_canaries",
}
# what every `dotnet test` of a leg asks: both reports, and no project passing without a test run
REPORTS = (
    "--coverage --coverage-output-format cobertura --report-xunit-trx",
    "--zero-tests-policy strict",
)
RESULTS = {
    "sem banco": "core",
    "com banco": "core-database",
    "arquitetura": "architecture",
    "canários": "build-canaries",
}
OTHER_WORKFLOWS = ("codeql.yml", "build-remoto.yml")


def job(name: str) -> str:
    return support.workflow_job(WORKFLOW.read_text(encoding="utf-8"), name)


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

    def test_the_ruler_proof_has_no_cache_because_it_restores_no_package(self) -> None:
        # setup-dotnet fails its post step when the cache folder was never created.
        self.assertNotIn("cache: true", job("ruler_proof"))

    def test_the_build_job_restores_locked_builds_warnings_as_errors_and_packs_it(self) -> None:
        text = job("build")

        self.assertIn("dotnet restore core/Core.slnx --locked-mode --force\n", text)
        self.assertIn("dotnet build core/Core.slnx --no-restore -warnaserror\n", text)
        self.assertNotIn("verify.py", text)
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
        self.assertIn("path: .verify-code/${{ matrix.results }}", text)
        self.assertIn("fetch-depth: ${{ matrix.history }}", text)
        for part, results in RESULTS.items():
            with self.subTest(part=part):
                # only the canaries read the diff of the pull request
                history = 0 if part == "canários" else 1
                leg = f"- part: {part}\n            results: {results}\n"
                self.assertIn(f"{leg}            history: {history}\n", text)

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

    def test_the_architecture_leg_tests_without_canaries_and_checks_the_format(self) -> None:
        text = job("core_tests")
        leg = step(text, ARCHITECTURE_TESTS)
        format_step = step(text, "dotnet format")

        for argument in (
            *REPORTS,
            "--filter-not-trait Category=RealService",
            "--filter-not-trait Category=BuildCanary",
            "--filter-not-trait Category=ProductionCanary",
            "--results-directory .verify-code/architecture ",
        ):
            with self.subTest(argument=argument):
                self.assertIn(argument, leg)
        self.assertIn("dotnet format core/Core.slnx --verify-no-changes --no-restore ", format_step)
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

    def test_only_the_database_leg_builds_the_database_image(self) -> None:
        text = job("core_tests")
        image = text.index("uses: ./.github/actions/build-database-image")

        self.assertIn("if: matrix.part == 'com banco'", text[image - 80 : image])

    def test_dotnet_fails_unless_every_leg_passed_and_measures_their_coverage(self) -> None:
        text = job("dotnet")

        self.assertIn("RESULT: ${{ needs.core_tests.result }}", text)
        self.assertIn('[ "$RESULT" = success ]', text)
        self.assertIn("TOOLS: ${{ needs.tools.result }}", text)
        self.assertIn('[ "$TOOLS" = success ]', text)
        self.assertIn("pattern: testes-nucleo-*", text)
        self.assertNotIn("--step build_core", text)
        self.assertNotIn("format_core", text)
        self.assertLess(text.index("testes-nucleo-*"), text.index(" coverage floors"))

    def test_dotnet_waits_for_the_reports_but_not_for_the_build_it_does_not_run(self) -> None:
        text = job("dotnet")

        self.assertIn("    needs: [changes, core_tests, tools]\n", text)
        self.assertNotIn("build-nucleo", text)
        self.assertNotIn("actions/setup-dotnet@", text)

    def test_tools_keeps_its_reports_where_the_pattern_of_dotnet_finds_them(self) -> None:
        text = job("tools")

        tools = step(text, "--step lint_tools test_tools")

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
