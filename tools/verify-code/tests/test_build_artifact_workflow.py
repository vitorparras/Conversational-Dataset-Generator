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
    "dependencies",
)
CONSUMERS = ("properties", "browser", "core_tests", "tools")
LEGS = {
    "sem banco": "test_core",
    "com banco": "test_core_database",
    # format_core, out of `dotnet`, keeps that job within the 10 minutes
    "arquitetura": "test_architecture format_core",
    "canários": "test_build_canaries",
}
RESULTS = {
    "sem banco": "core",
    "com banco": "core-database",
    "arquitetura": "architecture",
    "canários": "build-canaries",
}
OTHER_WORKFLOWS = ("codeql.yml", "build-remoto.yml")


def job(name: str) -> str:
    return support.workflow_job(WORKFLOW.read_text(encoding="utf-8"), name)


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

    def test_the_build_job_makes_the_build_with_the_step_of_the_ruler_and_packs_it(self) -> None:
        text = job("build")

        self.assertIn("verify.py --step build_core", text)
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

        steps = text.split("\n      - ")

        self.assertIn("fail-fast: false", text)
        for part, step in LEGS.items():
            with self.subTest(part=part):
                self.assertIn(f"- part: {part}\n", text)
                leg = next(s for s in steps if s.rstrip().endswith(f"--step {step}"))
                self.assertIn(f"if: matrix.part == '{part}'\n", leg)
        self.assertIn("path: .verify-code/${{ matrix.results }}", text)
        self.assertIn("fetch-depth: ${{ matrix.history }}", text)
        for part, results in RESULTS.items():
            with self.subTest(part=part):
                # only the canaries read the diff of the pull request
                history = 0 if part == "canários" else 1
                leg = f"- part: {part}\n            results: {results}\n"
                self.assertIn(f"{leg}            history: {history}\n", text)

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

        self.assertIn("--step test_real_service lint_tools test_tools\n", text)
        for results in ("real-service", "tools"):
            with self.subTest(results=results):
                upload = text[text.index(f"name: testes-nucleo-{results}\n") :]
                self.assertIn(f"path: .verify-code/{results}\n", upload)
