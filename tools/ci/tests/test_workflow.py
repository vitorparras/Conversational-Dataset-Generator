"""The job of verify-code.yml that runs the scripts: on pull requests, against their base."""

from __future__ import annotations

import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

from . import support

WORKFLOW = support.CI.parents[1] / ".github" / "workflows" / "verify-code.yml"
BASE = 'origin/"$GITHUB_BASE_REF"'


def job(name: str) -> str:
    text = WORKFLOW.read_text(encoding="utf-8")
    start = text.index(f"\n  {name}:\n") + 1
    following = re.search(r"^  \w+:\n", text[start + 1 :], re.MULTILINE)
    return text[start : start + 1 + following.start()] if following else text[start:]


class CommitsJobTests(unittest.TestCase):
    def test_the_job_runs_only_on_pull_requests(self) -> None:
        self.assertIn("if: github.event_name == 'pull_request'", job("commits"))

    def test_the_job_fetches_the_whole_history_to_reach_the_base(self) -> None:
        self.assertIn("fetch-depth: 0", job("commits"))

    def test_both_scripts_read_the_branch_against_the_base_of_the_pull_request(self) -> None:
        text = job("commits")

        self.assertIn(f"run: bash tools/ci/ai_attribution.sh {BASE}", text)
        self.assertIn(f"run: bash tools/ci/migration_order.sh {BASE}", text)

    def test_the_migrations_are_read_even_when_a_commit_was_refused(self) -> None:
        text = job("commits")
        migration = text[: text.index("migration_order.sh")].rsplit("- name:", 1)[1]

        self.assertIn("if: ${{ !cancelled() }}", migration)

    def test_the_gate_requires_the_job_green(self) -> None:
        gate = job("gate")

        required = gate.split("REQUIRED: >-", 1)[1].split("run:", 1)[0]

        self.assertRegex(gate, r"needs: \[[^\]]*\bcommits\]")
        self.assertIn("commits=${{ needs.commits.result }}", required)


class TrivyJobTests(unittest.TestCase):
    """The scan of the whole tree: trivy, then pip-audit, on the schedule and the manual run."""

    def test_the_job_runs_both_scripts_and_their_exit_code_decides(self) -> None:
        text = job("trivy")

        self.assertRegex(text, r"(?m)^        run: bash tools/ci/trivy\.sh$")
        retried = r"(?m)^        run: python3 tools/ci/retry\.py -- bash tools/ci/pip_audit\.sh$"
        self.assertRegex(text, retried)

    def test_only_the_database_download_is_tried_again_and_before_the_scan(self) -> None:
        """A finding whose line reads like the network never makes the whole scan run again."""
        text = job("trivy")
        download = (
            "run: python3 tools/ci/retry.py -- trivy image --download-db-only --no-progress"
            " --disable-telemetry --skip-version-check"
        )

        self.assertIn(download, text)
        self.assertLess(text.index(download), text.index("tools/ci/trivy.sh"))
        self.assertNotRegex(text, r"retry\.py -- bash tools/ci/trivy\.sh")

    def test_pip_audit_is_installed_and_runs_even_after_a_trivy_finding(self) -> None:
        steps = job("trivy").split("      - ")
        after = steps[next(i for i, s in enumerate(steps) if "tools/ci/trivy.sh" in s) + 1 :]

        self.assertEqual(len(after), 2)
        for step in after:
            with self.subTest(step=step.splitlines()[0]):
                self.assertIn("        if: ${{ !cancelled() }}\n", step)

    def test_the_action_checks_the_package_sum_before_extracting_it(self) -> None:
        action = support.CI.parents[1] / ".github" / "actions" / "install-trivy" / "action.yml"
        text = action.read_text(encoding="utf-8")
        check = (
            'echo "e24b1c51293c1b15e4ba8d45bbc7891ba053f90278ec2698f3562c993e145fe7  $archive"'
            " | sha256sum -c --strict -"
        )

        self.assertIn("uses: ./.github/actions/install-trivy", job("trivy"))
        self.assertRegex(text, rf"(?m)^ +{re.escape(check)}$")
        self.assertLess(text.index("curl"), text.index(check))
        self.assertLess(text.index(check), text.index("tar -xz"))

    def test_the_old_audit_job_is_gone_and_the_gate_never_waited_for_either(self) -> None:
        gate = job("gate")

        self.assertNotIn("\n  dependencies:\n", WORKFLOW.read_text(encoding="utf-8"))
        self.assertNotRegex(gate, r"needs: \[[^\]]*\b(dependencies|trivy)\b")


def steps(name: str) -> list[str]:
    """The steps of a job, each with its blanks as one space, as the shell reads a folded `run`."""
    return [" ".join(s.split()) + " " for s in job(name).split("\n      - ")[1:]]


def step(name: str, needle: str) -> str:
    return next(s for s in steps(name) if needle in s)


def position(name: str, needle: str) -> int:
    return next(i for i, s in enumerate(steps(name)) if needle in s)


EVEN_AFTER_A_FAILURE = "if: ${{ !cancelled() }} "
SERVICE_RESULTS = '"$GITHUB_WORKSPACE/.verify-code/service'
LINTERS = (
    "python -m ruff format --check --config ruff.toml {}",
    "python -m ruff check --config ruff.toml {}",
    "python -m pyright {}",
)


class PythonJobTests(unittest.TestCase):
    """The service is built, tested and linted by uv, pytest, ruff and pyright, called directly."""

    def test_the_environment_comes_from_the_lock_without_changing_it_before_the_tests(self) -> None:
        sync = "uv sync --locked --directory language-service"

        self.assertLess(position("python", sync), position("python", "-m pytest"))

    def test_the_tests_run_under_coverage_writing_where_the_coverage_step_reads(self) -> None:
        tests = step("python", "-m pytest")

        self.assertIn("uv run --locked --directory language-service coverage run", tests)
        self.assertIn(f'--data-file {SERVICE_RESULTS}/.coverage"', tests)
        self.assertIn(f'--junitxml {SERVICE_RESULTS}/pytest.xml"', tests)
        self.assertIn(f'-o {SERVICE_RESULTS}/coverage.xml"', step("python", "coverage xml"))

    def test_a_run_whose_tests_were_all_skipped_fails(self) -> None:
        ran = step("python", "tools/ci/tests_ran.py")

        self.assertIn(EVEN_AFTER_A_FAILURE, ran)
        self.assertIn(
            'python tools/ci/tests_ran.py "testes do serviço" .verify-code/service/pytest.xml ', ran
        )

    def test_each_security_noqa_needs_a_reason_and_each_linter_runs_even_after_a_failure(
        self,
    ) -> None:
        for command in ("python tools/ci/noqa_reason.py {}", *LINTERS):
            found = step("python", command.format("language-service") + " ")
            with self.subTest(command=command):
                self.assertIn(EVEN_AFTER_A_FAILURE, found)
                self.assertLess(
                    position("python", "uv sync --locked"), steps("python").index(found)
                )

    def test_the_old_steps_of_the_service_are_gone(self) -> None:
        self.assertNotRegex(job("python"), r"build_service|test_service|lint_service")


class ToolsJobTests(unittest.TestCase):
    def test_each_linter_checks_the_tools_even_after_a_failure(self) -> None:
        for command in LINTERS:
            with self.subTest(command=command):
                self.assertIn(EVEN_AFTER_A_FAILURE, step("tools", command.format("tools") + " "))

    def test_the_tools_are_still_tested_by_their_step_and_lint_tools_is_gone(self) -> None:
        self.assertIn(EVEN_AFTER_A_FAILURE, step("tools", "python tools/ci/tools_tests.py "))
        self.assertNotIn("lint_tools", job("tools"))


class PropertiesJobTests(unittest.TestCase):
    """Each side runs its properties; a side that ran none fails, apart from the other."""

    def test_the_core_runs_the_trait_over_the_build_of_the_build_job(self) -> None:
        core = step("properties", "--filter-trait Kind=Property")

        self.assertIn("dotnet test core/Core.slnx --no-build --report-xunit-trx ", core)
        # a project with no property exits with 8; the side as a whole must run one
        self.assertIn("--ignore-exit-code 8 ", core)
        self.assertIn("--results-directory .verify-code/properties ", core)

    def test_the_service_runs_the_mark_even_after_the_core_failed(self) -> None:
        service = step("properties", "pytest -m property")

        self.assertIn(EVEN_AFTER_A_FAILURE, service)
        self.assertIn("uv run --locked --directory language-service pytest -m property", service)
        self.assertIn('--junitxml "$GITHUB_WORKSPACE/.verify-code/properties/pytest.xml"', service)

    def test_each_side_that_ran_no_property_fails_on_its_own(self) -> None:
        for side, reports in (
            ("propriedades do núcleo (.NET)", ".verify-code/properties/*.trx"),
            ("propriedades do serviço (Python)", ".verify-code/properties/pytest.xml"),
        ):
            with self.subTest(side=side):
                found = step("properties", f'tools/ci/tests_ran.py "{side}" {reports} ')
                self.assertIn(EVEN_AFTER_A_FAILURE, found)

    def test_the_old_step_is_gone(self) -> None:
        self.assertNotIn("--step properties", job("properties"))


class ExitCodeTests(unittest.TestCase):
    """A failed test, property or finding fails its job: nothing in the job swallows the exit."""

    def test_no_step_of_the_jobs_that_replaced_the_executor_ignores_its_exit_code(self) -> None:
        for name in ("python", "tools", "properties"):
            with self.subTest(job=name):
                self.assertNotRegex(job(name), r"continue-on-error|\|\||set \+e")

    def test_both_linting_jobs_install_the_pinned_linters(self) -> None:
        pinned = "pip install -r tools/ci/lint-requirements.txt"
        for name in ("python", "tools"):
            with self.subTest(job=name):
                self.assertIn(
                    pinned,
                    " ".join(job(name).split()).replace(
                        "-r tools/ci/service-requirements.txt ", ""
                    ),
                )


class RulerProofTests(unittest.TestCase):
    """The job that planted defects in a copy left with the executor (#1106)."""

    def test_the_job_is_gone_and_nothing_waits_for_it(self) -> None:
        text = WORKFLOW.read_text(encoding="utf-8")

        self.assertNotIn("ruler_proof", text)


MANIFEST = support.CI.parents[1] / ".config" / "dotnet-tools.json"
# The reports each job merges: those of the core legs and the tools, or those of the service.
READ = {
    "dotnet": ".verify-code/*/*.cobertura.xml;.verify-code/tools/coverage.xml",
    "python": ".verify-code/service/coverage.xml",
}


class CoverageTests(unittest.TestCase):
    """The pinned ReportGenerator merges each job's reports; floors.py judges the merge (#1105)."""

    def test_the_manifest_pins_one_exact_version_of_reportgenerator(self) -> None:
        tools = json.loads(MANIFEST.read_text(encoding="utf-8"))["tools"]

        self.assertEqual(tools["dotnet-reportgenerator-globaltool"]["version"], "5.6.3")

    def test_each_job_merges_its_reports_and_floors_judges_what_was_merged(self) -> None:
        for name, reports in READ.items():
            with self.subTest(job=name):
                text = " ".join(job(name).split())
                restore = text.index(f"uses: {RESTORE_TOOLS}")
                merge = text.index(f'dotnet reportgenerator "-reports:{reports}"')
                floors = text.index(
                    "python tools/ci/floors.py .verify-code/coverage/Cobertura.xml "
                    + reports.replace(";", " ")
                )
                self.assertLess(restore, merge)
                self.assertLess(merge, floors)
                self.assertIn('"-reporttypes:Cobertura;MarkdownSummaryGithub"', text)
                self.assertIn(
                    'cat .verify-code/coverage/SummaryGithub.md >> "$GITHUB_STEP_SUMMARY"', text
                )
                self.assertIn("global-json-file: global.json", text)

    def test_no_job_measures_with_the_executor_or_keeps_a_table_to_compare(self) -> None:
        for name in READ:
            with self.subTest(job=name):
                text = job(name)
                for gone in ("--step coverage", "--previous", "actions/cache", "cobertura-"):
                    self.assertNotIn(gone, text)
                # The gate at the top of `dotnet` exits 1 on its own; the measuring steps follow it.
                measuring = text[text.index(RESTORE_TOOLS) :]
                self.assertNotRegex(measuring, r"continue-on-error|\|\||set \+e")


class ImagesScanTests(unittest.TestCase):
    """At night, offline_start scans the images the compose of the root has just built (#1139)."""

    def steps(self) -> list[str]:
        return job("offline_start").split("      - ")[1:]

    def test_the_images_of_the_compose_are_scanned_after_it_came_up(self) -> None:
        steps = self.steps()
        compose = next(i for i, s in enumerate(steps) if "tools/ci/compose_up.sh" in s)
        scan = next(i for i, s in enumerate(steps) if "tools/ci/trivy.sh" in s)

        self.assertIn("        id: compose\n", steps[compose])
        self.assertLess(compose, scan)
        self.assertIn("docker compose --env-file .env.example config --images", steps[scan])
        self.assertIn('tools/ci/trivy.sh --images "$RUNNER_TEMP/trivy-imagens"', steps[scan])
        self.assertIn("uses: ./.github/actions/install-trivy", job("offline_start"))

    def test_trivy_runs_only_when_the_images_were_built(self) -> None:
        after = self.steps()[
            next(i for i, s in enumerate(self.steps()) if "compose_up.sh" in s) + 1 :
        ]

        self.assertEqual(len(after), 6)
        for step in after:
            with self.subTest(step=step.splitlines()[0]):
                self.assertIn(
                    "if: ${{ !cancelled() && steps.compose.outcome == 'success' }}\n", step
                )
                self.assertNotIn("continue-on-error", step)

    def test_the_job_has_ten_more_minutes_for_the_images_and_ten_for_zap(self) -> None:
        self.assertRegex(job("offline_start"), r"(?m)^    timeout-minutes: 80$")

    def test_the_sbom_and_the_licenses_are_kept_even_after_a_finding(self) -> None:
        upload = self.steps()[-1]

        self.assertIn("actions/upload-artifact@", upload)
        self.assertIn("name: trivy-imagens-${{ github.run_attempt }}", upload)
        self.assertRegex(upload, r"(?m)^          path: \$\{\{ runner\.temp \}\}/trivy-imagens$")
        self.assertIn("retention-days: 14\n", upload)
        self.assertIn("if-no-files-found: error", upload)


REMOTE = WORKFLOW.with_name("build-remoto.yml")
NIGHT_JOBS = {
    "mutation_modules": "Módulos críticos da mutação",
    "mutation_module": "Mutação (${{ matrix.module }})",
    "mutation_nightly": "Issue da mutação noturna",
    "mutation": "Mutação nos módulos críticos",
}
REMOTE_JOBS = {
    "mutation_modules": "Módulos da mutação do diff",
    "mutation_module": "Mutação do diff (${{ matrix.module }})",
}


def remote_job(name: str) -> str:
    text = REMOTE.read_text(encoding="utf-8")
    start = text.index(f"\n  {name}:\n")
    following = re.search(r"\n  [a-z_]+:\n", text[start + 1 :])
    return text[start : start + 1 + following.start()] if following else text[start:]


RESTORE_TOOLS = "./.github/actions/restore-dotnet-tools"
ACTION = support.CI.parents[1] / ".github" / "actions" / "restore-dotnet-tools" / "action.yml"


class DotnetToolsTests(unittest.TestCase):
    """ReportGenerator and Stryker.NET come from a nupkg whose SHA-512 is pinned (#1222)."""

    def test_every_tool_of_both_manifests_has_its_sum_pinned_in_the_action(self) -> None:
        action = ACTION.read_text(encoding="utf-8")
        for manifest in (MANIFEST, support.CI.parents[1] / "core" / "dotnet-tools.json"):
            for name, tool in json.loads(manifest.read_text(encoding="utf-8"))["tools"].items():
                with self.subTest(tool=name):
                    version = re.escape(tool["version"])
                    pin = rf'"{re.escape(name)} {version}"\) sum=[0-9a-f]{{128}} ;;'
                    self.assertRegex(action, pin)

    def test_the_sum_is_checked_before_a_restore_that_reads_only_the_local_folder(self) -> None:
        action = ACTION.read_text(encoding="utf-8")
        check = 'echo "$sum  $nupkg" | sha512sum -c --strict -'
        restore = 'dotnet tool restore --configfile "$config"'

        self.assertLess(action.index("curl"), action.index(check))
        self.assertLess(action.index(check), action.index(restore))
        self.assertIn("<clear />", action)
        self.assertNotIn("nuget.config", action)

    def run_action(self, manifest: str) -> tuple[int, str, Path]:
        """The action's script with a curl that writes a forged nupkg and a dotnet that records."""
        root = Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, root)
        fakes, folder = root / "bin", root / "core"
        fakes.mkdir()
        folder.mkdir()
        (folder / "dotnet-tools.json").write_text(manifest, encoding="utf-8")
        python = Path(sys.executable).as_posix()
        scripts = {
            "python3": f'[ "$1" = tools/ci/retry.py ] && {{ shift 2; exec "$@"; }}\n'
            f'exec "{python}" "$@"\n',
            "curl": 'while [ "$1" != -o ]; do shift; done; echo zqx > "$2"\n',
            "dotnet": f'echo "$@" > "{(root / "dotnet").as_posix()}"\n',
        }
        for name, body in scripts.items():
            (fakes / name).write_text(
                "#!/usr/bin/env bash\n" + body, encoding="utf-8", newline="\n"
            )
            (fakes / name).chmod(0o755)
        script = ACTION.read_text(encoding="utf-8").split("      run: |\n", 1)[1]
        body = "\n".join(line[8:] for line in script.splitlines())
        env = {
            **os.environ,
            "PATH": f"{fakes}{os.pathsep}{os.environ['PATH']}",
            "RUNNER_TEMP": str(root),
            "FOLDER": str(folder),
        }
        assert support.BASH is not None
        done = subprocess.run(
            [support.BASH, "-c", body],
            cwd=support.CI.parents[1],
            env=env,
            capture_output=True,
            text=True,
            encoding="utf-8",
            check=False,
        )
        return done.returncode, done.stdout + done.stderr, root / "dotnet"

    def test_a_nupkg_that_does_not_match_its_sum_is_never_restored(self) -> None:
        manifest = '{"tools": {"dotnet-stryker": {"version": "5.0.0"}}}'

        code, output, restored = self.run_action(manifest)

        self.assertNotEqual(code, 0, output)
        self.assertIn("FAILED", output)
        self.assertFalse(restored.exists())

    def test_a_version_without_a_pinned_sum_fails_before_any_download(self) -> None:
        manifest = '{"tools": {"dotnet-stryker": {"version": "9.9.9"}}}'

        code, output, restored = self.run_action(manifest)

        self.assertNotEqual(code, 0, output)
        self.assertIn("dotnet-stryker 9.9.9", output)
        self.assertIn("não tem soma SHA-512 fixada nesta action", output)
        self.assertFalse(restored.exists())

    def test_no_job_restores_a_tool_straight_from_the_feed(self) -> None:
        for path in (WORKFLOW, REMOTE):
            with self.subTest(workflow=path.name):
                self.assertNotIn("dotnet tool restore", path.read_text(encoding="utf-8"))

    def test_the_mutation_installs_stryker_from_its_pinned_nupkg_before_mutating(self) -> None:
        for text in (job("mutation_module"), remote_job("mutation_module")):
            restore = text.index(f"uses: {RESTORE_TOOLS}")
            self.assertIn("folder: core", text[restore : text.index("mutate.py")])


class MutationTests(unittest.TestCase):
    """The jobs call the mutation script of tools/ci straight, with no executor (#1105)."""

    def test_the_night_lists_every_critical_module_without_a_base(self) -> None:
        listing = job("mutation_modules")

        self.assertIn('modules=$(python tools/ci/mutate.py --modules 2> "$RUNNER_TEMP', listing)
        self.assertNotIn("--base", listing)

    def test_each_job_of_the_night_mutates_its_module_and_keeps_the_report(self) -> None:
        self.assertIn(
            'python tools/ci/mutate.py --module "$MODULE"'
            ' | tee "$RUNNER_TEMP/mutacao/relatorio.txt"',
            job("mutation_module"),
        )

    def test_the_issue_of_the_night_comes_from_the_script_of_tools_ci(self) -> None:
        self.assertIn(
            "run: python tools/ci/mutation_issue.py"
            ' "$RUNNER_TEMP/relatorios" "$RUN_URL" "$MODULES"',
            job("mutation_nightly"),
        )

    def test_the_remote_build_mutates_the_diff_against_main_with_the_same_script(self) -> None:
        self.assertIn(
            "python tools/ci/mutate.py --modules --base origin/main", remote_job("mutation_modules")
        )
        self.assertIn(
            'python tools/ci/mutate.py --module "$MODULE" --base origin/main',
            remote_job("mutation_module"),
        )

    def test_no_workflow_runs_the_mutation_through_the_executor(self) -> None:
        for path in (WORKFLOW, REMOTE):
            with self.subTest(workflow=path.name):
                text = path.read_text(encoding="utf-8")
                self.assertNotIn("--step mutation", text)
                self.assertNotIn("--mutation-modules", text)
                self.assertNotIn("tools/verify-code/mutation_issue.py", text)

    def test_the_jobs_keep_their_names(self) -> None:
        for name, title in NIGHT_JOBS.items():
            with self.subTest(job=name):
                self.assertIn(f"\n    name: {title}\n", job(name))
        for name, title in REMOTE_JOBS.items():
            with self.subTest(remote=name):
                self.assertIn(f"\n    name: {title}\n", remote_job(name))


class ZapScanTests(unittest.TestCase):
    """At night, offline_start runs the passive baseline of ZAP over the core still up (#1141)."""

    def steps(self) -> list[str]:
        return job("offline_start").split("      - ")[1:]

    def test_the_compose_leaves_the_installation_up_and_zap_runs_right_after_it(self) -> None:
        steps = self.steps()
        compose = next(i for i, s in enumerate(steps) if "tools/ci/compose_up.sh" in s)

        self.assertRegex(steps[compose], r"(?m)^        run: bash tools/ci/compose_up\.sh --keep$")
        scan = steps[compose + 1]
        self.assertRegex(scan, r'(?m)^        run: bash tools/ci/zap\.sh "\$RUNNER_TEMP/zap"$')
        self.assertIn("timeout-minutes: 10\n", scan)

    def test_the_reports_are_kept_even_after_a_finding(self) -> None:
        steps = self.steps()
        upload = steps[next(i for i, s in enumerate(steps) if "tools/ci/zap.sh" in s) + 1]

        self.assertIn("actions/upload-artifact@", upload)
        self.assertIn("name: zap-${{ github.run_attempt }}", upload)
        self.assertRegex(upload, r"(?m)^          path: \$\{\{ runner\.temp \}\}/zap$")
        self.assertIn("retention-days: 14\n", upload)

    def test_a_zap_that_stops_before_the_folder_leaves_the_failure_to_zap_not_the_upload(
        self,
    ) -> None:
        steps = self.steps()
        upload = steps[next(i for i, s in enumerate(steps) if "tools/ci/zap.sh" in s) + 1]

        self.assertIn("if-no-files-found: warn\n", upload)

    def test_zap_runs_only_at_night_or_by_hand_in_no_job_of_its_own(self) -> None:
        text = WORKFLOW.read_text(encoding="utf-8")

        self.assertEqual(text.count("tools/ci/zap.sh"), 1)
        self.assertIn("tools/ci/zap.sh", job("offline_start"))
        self.assertIn(
            "(github.event_name == 'schedule' || github.event_name == 'workflow_dispatch')",
            job("offline_start").splitlines()[3],
        )
