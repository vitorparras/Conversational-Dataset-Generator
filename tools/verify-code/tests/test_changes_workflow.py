"""Tests for how the workflow dispenses the heavy jobs while the required checks keep reporting."""

from __future__ import annotations

import re
import shutil
import subprocess
import tempfile
import unittest
from collections.abc import Callable
from pathlib import Path
from typing import Any

import yaml

from steps import changes, tested_tree

from . import support

WORKFLOWS = support.VERIFY_CODE.parents[1] / ".github" / "workflows"
WORKFLOW = WORKFLOWS / "verify-code.yml"
DOCS = WORKFLOWS / "verify-docs.yml"
CODEQL = WORKFLOWS / "codeql.yml"
DISPENSED = (
    "dotnet",
    "tools",
    "python",
    "properties",
    "package",
    "offline_start",
    "service_folder",
    "mutation_modules",
    "ruler_proof",
    "browser",
    "build",
    "core_tests",
)
WAITS_FOR_THE_BUILD = {
    "properties": "[changes, build]",
    "browser": "[changes, build]",
    "core_tests": "[changes, build]",
    "tools": "[changes, build]",
    "dotnet": "[changes, core_tests, tools]",
}
ALWAYS = (
    "dependencies",
    "secrets",
    "trivy",
    "static_analysis",
    "pr_size",
    "ai_attribution",
    "changes",
)
HEAVY_ONLY = "needs.changes.outputs.heavy != 'false'"
NOT_CANCELLED = "!cancelled()"
NIGHT = "github.event_name == 'schedule' || github.event_name == 'workflow_dispatch'"
NIGHTLY = ("package", "offline_start", "service_folder", "mutation_modules", "ruler_proof")
GATE = (
    "changes",
    "build",
    "core_tests",
    "tools",
    "dotnet",
    "python",
    "properties",
    "browser",
    "secrets",
    "static_analysis",
    "pr_size",
    "ai_attribution",
)
DISPENSABLE = ("build", "core_tests", "tools", "dotnet", "python", "properties", "browser")
REQUIRED = ("secrets", "static_analysis", "pr_size", "ai_attribution")
BASH = shutil.which("bash")


def job(name: str) -> str:
    return support.workflow_job(WORKFLOW.read_text(encoding="utf-8"), name)


def codeql_job(name: str) -> str:
    return support.workflow_job(CODEQL.read_text(encoding="utf-8"), name)


def aggregator_script(name: str = "mutation") -> str:
    """The `run:` block of an aggregator, as bash runs it."""
    text = job(name)
    block = text[text.index("        run: |\n") + len("        run: |\n") :]
    lines = block.splitlines()
    end = next((i for i, line in enumerate(lines) if line and not line.startswith(" " * 10)), None)
    return "\n".join(line[10:] for line in lines[:end])


def aggregate(*results: str, event: str = "schedule") -> int:
    """The exit code of the aggregator for the results GitHub would hand it, in the order of
    CLASSIFICATION, HEAVY, LISTED, MODULES and MATRIX; EVENT names what started the run."""
    assert BASH is not None
    names = ("CLASSIFICATION", "HEAVY", "LISTED", "MODULES", "MATRIX")
    given = {"EVENT": event, "PATH": "/usr/bin:/bin"}
    done = subprocess.run(
        [BASH, "-c", aggregator_script()],
        env={**dict(zip(names, results, strict=True)), **given},
        capture_output=True,
        text=True,
        check=False,
    )
    return done.returncode


def gate(classification: str, heavy: str, **results: str) -> int:
    """The exit code of the gate when every job it waits for succeeded but the ones named."""
    assert BASH is not None
    given = {name: results.get(name, "success") for name in DISPENSABLE + REQUIRED}
    env = {
        "CLASSIFICATION": classification,
        "HEAVY": heavy,
        "DISPENSABLE": " ".join(f"{n}={given[n]}" for n in DISPENSABLE),
        "REQUIRED": " ".join(f"{n}={given[n]}" for n in REQUIRED),
        "PATH": "/usr/bin:/bin",
    }
    done = subprocess.run(
        [BASH, "-c", aggregator_script("gate")],
        env=env,
        capture_output=True,
        text=True,
        check=False,
    )
    return done.returncode


class ChangesWorkflowTests(unittest.TestCase):
    def test_the_classification_asks_for_the_diff_of_the_pull_request_only(self) -> None:
        text = job("changes")

        self.assertIn("fetch-depth: 0", text)
        self.assertIn("verify.py --changes", text)
        env, run = text[text.index("      - id: classify") :].split("        run:", 1)
        self.assertIn("format('origin/{0}', github.base_ref)", env)
        self.assertIn("BASE: ${{ github.event_name == 'pull_request' &&", env)
        self.assertIn('${BASE:+--base "$BASE"}', run)
        self.assertNotIn("${{", run)
        self.assertIn('>> "$GITHUB_OUTPUT"', text)

    def test_only_a_push_asks_whether_a_pull_request_tested_the_tree(self) -> None:
        text = job("changes")

        self.assertIn("TESTED_SHA: ${{ github.event_name == 'push' && github.sha || '' }}", text)
        self.assertIn('${TESTED_SHA:+--tested-sha "$TESTED_SHA" --repository', text)
        for permission in ("contents: read", "actions: read", "checks: read"):
            self.assertIn(f"      {permission}\n", text)
        for output in ("heavy", "tested_run", "tested_head", "promote"):
            self.assertIn(f"{output}: ${{{{ steps.classify.outputs.{output} }}}}", text)

    def test_a_pull_request_run_records_the_tree_of_the_merge_ref_it_checked_out(self) -> None:
        text = job("changes")
        record = text[text.index("      - id: tree") : text.index("      - id: classify")]

        self.assertIn("if: github.event_name == 'pull_request'", record)
        self.assertIn("git rev-parse 'HEAD^{tree}'", record)
        self.assertIn("name: arvore-${{ steps.tree.outputs.tree }}", record)
        self.assertIn("overwrite: true", record)
        self.assertIn(
            tested_tree.TREE_ARTIFACT.format(tree="${{ steps.tree.outputs.tree }}"), record
        )
        self.assertLess(text.index("      - id: tree"), text.index("      - id: classify"))

    def test_the_promotion_runs_on_a_push_with_a_tested_tree_and_only_for_the_tables_it_has(
        self,
    ) -> None:
        text = job("promote_coverage")

        self.assertIn(
            "if: ${{ github.event_name == 'push' && needs.changes.outputs.tested_run", text
        )
        steps = re.split(r"^      - ", text, flags=re.MULTILINE)[1:]
        self.assertEqual(len(steps), 4)
        for step in steps:
            self.assertIn("if: contains(needs.changes.outputs.promote, matrix.language)", step)
        self.assertIn("key: cobertura-${{ matrix.language }}-${{ github.sha }}", text)
        self.assertIn("path: ${{ runner.temp }}/cobertura-main\n", text)
        self.assertNotIn('run: gh run download "${{', text)

    def test_the_promotion_brings_the_downloader_it_runs_before_it_runs_it(self) -> None:
        text = job("promote_coverage")

        self.assertIn("sparse-checkout: tools/verify-code", text)
        self.assertLess(text.index("actions/checkout@"), text.index("tools/verify-code/retry.py"))

    def test_one_language_failing_does_not_cancel_the_promotion_of_the_other(self) -> None:
        self.assertIn("fail-fast: false", job("promote_coverage"))

    def test_each_job_that_measures_the_coverage_keeps_the_table_for_the_promotion(self) -> None:
        for name in ("dotnet", "python"):
            with self.subTest(job=name):
                text = job(name)
                upload = text[text.index("Guardar o by-area.md do pull request") :]
                upload = upload[: upload.index("      - name: Separar")]

                self.assertIn("if: github.event_name == 'pull_request'", upload)
                head = "${{ github.event.pull_request.head.sha }}"
                expected = tested_tree.ARTIFACT.format(language=name, head=head)
                self.assertIn(f"name: {expected}", upload)
                self.assertIn("if-no-files-found: error", upload)
                self.assertIn("path: .verify-code/coverage/by-area.md", upload)

    def test_the_heavy_jobs_wait_for_the_classification_and_run_unless_it_dispenses_them(
        self,
    ) -> None:
        for name in DISPENSED:
            with self.subTest(job=name):
                text = job(name)
                self.assertIn(f"needs: {WAITS_FOR_THE_BUILD.get(name, 'changes')}\n", text)
                condition = next(line for line in text.splitlines() if line.startswith("    if:"))
                self.assertIn(HEAVY_ONLY, condition)
                self.assertIn(NOT_CANCELLED, condition)

    def test_a_failed_classification_runs_the_heavy_jobs_instead_of_skipping_them(self) -> None:
        for name in DISPENSED:
            with self.subTest(job=name):
                condition = next(
                    line for line in job(name).splitlines() if line.startswith("    if:")
                )
                self.assertNotIn("needs.changes.result == 'success'", condition)
                self.assertNotIn("heavy == 'true'", condition)

    def test_the_schedule_skips_the_fast_gate(self) -> None:
        for name in set(DISPENSED) - set(NIGHTLY):
            with self.subTest(job=name):
                self.assertIn("github.event_name != 'schedule'", job(name))

    def test_the_heavy_jobs_run_only_on_the_schedule_and_the_manual_run(self) -> None:
        exact = {
            **dict.fromkeys(
                NIGHTLY, f"    if: ${{{{ !cancelled() && {HEAVY_ONLY} && ({NIGHT}) }}}}\n"
            ),
            **dict.fromkeys(("dependencies", "trivy"), f"    if: ${{{{ {NIGHT} }}}}\n"),
        }
        for name, condition in exact.items():
            with self.subTest(job=name):
                self.assertIn(condition, job(name))

    def test_the_schedule_and_the_manual_run_mutate_every_module(self) -> None:
        self.assertIn("workflow_dispatch:", WORKFLOW.read_text(encoding="utf-8"))
        lister = job("mutation_modules")
        self.assertIn("verify.py --mutation-modules 2>", lister)
        self.assertNotIn("--base", lister)

    def test_leaving_the_draft_does_not_repeat_the_gate_on_the_same_head(self) -> None:
        document = yaml.safe_load(WORKFLOW.read_text(encoding="utf-8"))
        triggers = document[True]  # PyYAML reads the key `on` as True.

        self.assertEqual(triggers["pull_request"]["types"], ["opened", "synchronize", "reopened"])

    def test_push_schedule_and_the_manual_run_keep_their_triggers(self) -> None:
        document = yaml.safe_load(WORKFLOW.read_text(encoding="utf-8"))
        triggers = document[True]

        self.assertEqual(list(triggers), ["workflow_dispatch", "pull_request", "push", "schedule"])
        self.assertEqual(triggers["push"], {"branches": ["main"]})
        self.assertEqual(triggers["schedule"], [{"cron": "17 4 * * *"}])

    def test_a_draft_runs_the_same_gate_as_any_pull_request(self) -> None:
        self.assertNotIn("draft", WORKFLOW.read_text(encoding="utf-8"))

    def test_the_light_jobs_never_wait_for_the_classification_nor_depend_on_it(self) -> None:
        for name in ALWAYS:
            with self.subTest(job=name):
                self.assertNotIn("needs.changes", job(name))
        for name in set(ALWAYS) - {"changes"}:
            with self.subTest(job=name):
                self.assertNotIn("needs: changes", job(name))

    def test_the_aggregator_always_reports_and_looks_at_the_classification(self) -> None:
        text = job("mutation")

        self.assertIn("needs: [changes, mutation_modules, mutation_module]", text)
        self.assertIn("    if: ${{ always() && github.event_name != 'pull_request' }}\n", text)
        self.assertIn("name: Mutação nos módulos críticos", text)

    def test_the_gate_waits_for_every_job_a_pull_request_runs_and_reads_its_result(self) -> None:
        text = job("gate")

        self.assertIn(f"    needs: [{', '.join(GATE)}]\n", text)
        self.assertIn("    if: ${{ always() && github.event_name == 'pull_request' }}\n", text)
        self.assertIn("name: Portão do pull request", text)
        env = text[text.index("DISPENSABLE: >-") : text.index("        run: |")]
        dispensable, required = env.split("REQUIRED: >-")
        for names, block in ((DISPENSABLE, dispensable), (REQUIRED, required)):
            self.assertEqual(
                re.findall(r"(\w+)=\$\{\{ needs\.(\w+)\.result \}\}", block),
                [(name, name) for name in names],
            )
        self.assertIn("HEAVY: ${{ needs.changes.outputs.heavy }}", text)
        self.assertIn("CLASSIFICATION: ${{ needs.changes.result }}", text)

    def test_every_job_outside_the_gate_stays_out_of_the_pull_request(self) -> None:
        outside = (
            "github.event_name == 'push'",
            "github.event_name != 'pull_request'",
            NIGHT,
            "&& github.event_name == 'schedule' &&",
            "needs.mutation_modules.result == 'success'",
        )
        jobs = yaml.safe_load(WORKFLOW.read_text(encoding="utf-8"))["jobs"]
        for name, body in jobs.items():
            if name in (*GATE, "gate"):
                continue
            with self.subTest(job=name):
                self.assertTrue(any(clause in body.get("if", "") for clause in outside))
        self.assertIn(NIGHT, jobs["mutation_modules"]["if"])

    def test_no_workflow_filters_by_path_because_that_leaves_the_required_check_pending(
        self,
    ) -> None:
        for path in WORKFLOWS.glob("*.yml"):
            with self.subTest(workflow=path.name):
                self.assertIsNone(
                    re.search(r"^\s+paths(-ignore)?:", path.read_text(encoding="utf-8"), re.M)
                )

    def test_the_documentation_check_still_runs_whole_on_every_pull_request(self) -> None:
        text = DOCS.read_text(encoding="utf-8")

        self.assertNotIn("needs.changes", text)
        self.assertNotIn("heavy", text)

    def test_the_documentation_check_lints_the_docs_verifier_the_battery_may_dispense(
        self,
    ) -> None:
        text = DOCS.read_text(encoding="utf-8")

        self.assertIn("pip install -r tools/verify-code/lint-requirements.txt", text)
        for command in (
            "ruff format --check --config ruff.toml tools/verify-docs",
            "ruff check --config ruff.toml tools/verify-docs",
            "pyright tools/verify-docs",
        ):
            with self.subTest(command=command):
                self.assertIn(f"python -m {command}\n", text)
        warm = "retry.py -- python -m pyright --version\n"
        self.assertLess(text.index(warm), text.index("python -m pyright tools/verify-docs"))


class CodeqlWorkflowTests(unittest.TestCase):
    def setUp(self) -> None:
        self.jobs = yaml.safe_load(CODEQL.read_text(encoding="utf-8"))["jobs"]

    def test_the_classification_is_the_one_of_the_battery_and_only_for_a_pull_request(
        self,
    ) -> None:
        text = codeql_job("changes")

        self.assertIn("fetch-depth: 0", text)
        self.assertIn(
            "BASE: ${{ github.event_name == 'pull_request' && "
            "format('origin/{0}', github.base_ref) || '' }}",
            text,
        )
        self.assertIn(
            'python tools/verify-code/verify.py --changes --codeql ${BASE:+--base "$BASE"} '
            '>> "$GITHUB_OUTPUT"',
            text,
        )
        self.assertNotIn("tested-sha", text)
        self.assertEqual(
            self.jobs["changes"]["outputs"], {"heavy": "${{ steps.classify.outputs.heavy }}"}
        )

    def test_the_analysis_runs_unless_the_classification_dispensed_it(self) -> None:
        analyze = self.jobs["analyze"]

        self.assertEqual(analyze["needs"], "changes")
        self.assertEqual(analyze["if"], f"${{{{ {NOT_CANCELLED} && {HEAVY_ONLY} }}}}")

    def test_a_dispensed_analysis_still_answers_each_required_check_by_name(self) -> None:
        analyze, dispensed = self.jobs["analyze"], self.jobs["dispensed"]

        self.assertEqual(dispensed["name"], analyze["name"])
        self.assertEqual(dispensed["needs"], "changes")
        self.assertEqual(dispensed["if"], "needs.changes.outputs.heavy == 'false'")
        self.assertEqual(
            [leg["language"] for leg in dispensed["strategy"]["matrix"]["include"]],
            [leg["language"] for leg in analyze["strategy"]["matrix"]["include"]],
        )
        self.assertEqual(
            sorted(leg["language"] for leg in analyze["strategy"]["matrix"]["include"]),
            ["csharp", "python"],
        )
        self.assertEqual(analyze["name"], "Análise CodeQL (${{ matrix.language }})")
        self.assertNotIn("uses", str(dispensed["steps"]))


@unittest.skipIf(BASH is None, "bash is needed to run the aggregator as the runner does")
class AggregatorTests(unittest.TestCase):
    def test_a_dispensed_run_passes_when_the_classification_dispensed_every_job(self) -> None:
        self.assertEqual(aggregate("success", "false", "skipped", "", "skipped"), 0)

    def test_a_dispensed_classification_does_not_accept_a_list_or_a_matrix_that_ran(self) -> None:
        self.assertEqual(aggregate("success", "false", "success", '["a"]', "success"), 1)
        self.assertEqual(aggregate("success", "false", "skipped", "", "success"), 1)

    def test_a_push_to_main_passes_with_no_list_and_no_matrix(self) -> None:
        self.assertEqual(aggregate("success", "true", "skipped", "", "skipped", event="push"), 0)
        self.assertEqual(aggregate("failure", "", "skipped", "", "skipped", event="push"), 0)

    def test_a_push_to_main_does_not_accept_a_mutation_that_ran(self) -> None:
        ran = aggregate("success", "true", "success", '["a"]', "success", event="push")

        self.assertEqual(ran, 1)

    def test_a_matrix_of_the_modules_the_list_named_passes_when_it_is_green(self) -> None:
        self.assertEqual(aggregate("success", "true", "success", '["a","b"]', "success"), 0)

    def test_a_matrix_that_ran_and_failed_or_was_cancelled_reproves(self) -> None:
        for matrix in ("failure", "cancelled"):
            with self.subTest(matrix=matrix):
                self.assertEqual(aggregate("success", "true", "success", '["a"]', matrix), 1)

    def test_a_skipped_matrix_reproves_when_the_list_named_modules(self) -> None:
        self.assertEqual(aggregate("success", "true", "success", '["a"]', "skipped"), 1)

    def test_an_empty_matrix_passes_only_when_the_list_declared_that_no_module_is_reached(
        self,
    ) -> None:
        self.assertEqual(aggregate("success", "true", "success", "[]", "skipped"), 0)
        self.assertEqual(aggregate("success", "true", "success", "[]", "success"), 1)

    def test_a_failed_or_skipped_list_reproves_whatever_the_matrix_did(self) -> None:
        for listed in ("failure", "cancelled", "skipped"):
            with self.subTest(listed=listed):
                self.assertEqual(aggregate("success", "true", listed, "", "skipped"), 1)
                self.assertEqual(aggregate("success", "true", listed, "[]", "skipped"), 1)

    def test_an_empty_matrix_needs_a_classification_that_succeeded(self) -> None:
        for classification in ("failure", "cancelled", "skipped", ""):
            with self.subTest(classification=classification):
                self.assertEqual(aggregate(classification, "", "success", "[]", "skipped"), 1)
        self.assertEqual(aggregate("success", "true", "success", "[]", "skipped"), 0)

    def test_the_schedule_and_the_manual_run_reprove_a_mutation_that_did_not_run(self) -> None:
        for event in ("schedule", "workflow_dispatch"):
            with self.subTest(event=event):
                self.assertEqual(
                    aggregate("success", "true", "skipped", "", "skipped", event=event), 1
                )
                self.assertEqual(
                    aggregate("success", "true", "success", '["a"]', "success", event=event), 0
                )

    def test_a_failed_classification_reproves_a_skipped_list_and_accepts_a_green_run(self) -> None:
        self.assertEqual(aggregate("failure", "", "skipped", "", "skipped"), 1)
        self.assertEqual(aggregate("failure", "false", "skipped", "", "skipped"), 1)
        self.assertEqual(aggregate("failure", "", "success", '["a"]', "success"), 0)


@unittest.skipIf(BASH is None, "bash is needed to run the gate as the runner does")
class GateTests(unittest.TestCase):
    def test_a_green_pull_request_passes(self) -> None:
        self.assertEqual(gate("success", "true"), 0)

    def test_a_failed_or_cancelled_job_reproves(self) -> None:
        for name in DISPENSABLE + REQUIRED:
            for result in ("failure", "cancelled"):
                with self.subTest(job=name, result=result):
                    self.assertEqual(gate("success", "true", **{name: result}), 1)

    def test_the_heavy_jobs_may_be_skipped_only_when_the_classification_dispensed_them(
        self,
    ) -> None:
        skipped = dict.fromkeys(DISPENSABLE, "skipped")

        self.assertEqual(gate("success", "false", **skipped), 0)
        self.assertEqual(gate("success", "true", **skipped), 1)
        self.assertEqual(gate("failure", "false", **skipped), 1)
        self.assertEqual(gate("failure", "", **skipped), 1)
        for name in DISPENSABLE:
            with self.subTest(job=name):
                self.assertEqual(gate("success", "true", **{name: "skipped"}), 1)

    def test_a_failed_classification_passes_when_every_job_ran_green(self) -> None:
        self.assertEqual(gate("failure", ""), 0)

    def test_the_light_jobs_are_never_dispensed(self) -> None:
        for name in REQUIRED:
            with self.subTest(job=name):
                self.assertEqual(gate("success", "false", **{name: "skipped"}), 1)


REQUIRED_CHECKS = (
    "Portão do pull request",
    "Verificações de documentação",
    "Análise CodeQL (csharp)",
    "Análise CodeQL (python)",
)
PULL_REQUEST_CLAUSES: dict[str, Callable[[str], bool]] = {
    "!cancelled()": lambda heavy: True,
    "always()": lambda heavy: True,
    "github.event_name == 'pull_request'": lambda heavy: True,
    "github.event_name != 'schedule'": lambda heavy: True,
    HEAVY_ONLY: lambda heavy: heavy != "false",
    "needs.changes.outputs.heavy == 'false'": lambda heavy: heavy == "false",
}


def runs_on_pull_request(body: dict[str, Any], heavy: str) -> bool:
    """Whether a job runs on a pull request; a clause outside the table fails the test."""
    condition = str(body.get("if", "")).removeprefix("${{").removesuffix("}}").strip()
    clauses = [c.strip() for c in condition.split("&&")] if condition else []
    return all(PULL_REQUEST_CLAUSES[clause](heavy) for clause in clauses)


def check_names(body: dict[str, Any]) -> list[str]:
    """The names a job reports, one per leg of its matrix when it has one."""
    legs = body.get("strategy", {}).get("matrix", {}).get("include", [{}])
    name = str(body["name"])
    return [name.replace("${{ matrix.language }}", leg.get("language", "")) for leg in legs]


@unittest.skipIf(BASH is None, "bash is needed to run the gate as the runner does")
class RequiredChecksTests(unittest.TestCase):
    """Documents only, tools/verify-docs only and code: the four required checks answer each."""

    CASES = (
        ("documentação", {"docs/roadmap/001-x.md": "y\n"}, "false", "dispensed"),
        ("verify-docs", {"tools/verify-docs/verify.py": "y\n"}, "false", "analyze"),
        ("código", {"core/src/A.cs": "class A {}\n"}, "true", "analyze"),
    )

    def classify(self, files: dict[str, str]) -> tuple[str, str]:
        """The heavy output of the battery and of the analysis for a pull request of ``files``."""
        with tempfile.TemporaryDirectory() as tmp:
            repo = support.git_repository(Path(tmp))
            for name, text in files.items():
                support.write(repo, name, text)
            support.git(repo, "add", ".")
            support.git(repo, "commit", "-q", "-m", "change")
            ctx = support.context(repo, None, "main")
            battery = changes.verdict(ctx)
            analysis = changes.verdict(ctx, dispense_verifier=False)
        return str(battery.heavy).lower(), str(analysis.heavy).lower()

    def test_each_required_check_is_answered_by_one_job_that_runs(self) -> None:
        workflows = {
            name: yaml.safe_load((WORKFLOWS / name).read_text(encoding="utf-8"))["jobs"]
            for name in ("verify-code.yml", "verify-docs.yml", "codeql.yml")
        }
        for case, files, battery_expected, analysis_job in self.CASES:
            with self.subTest(case=case):
                battery, analysis = self.classify(files)
                self.assertEqual(battery, battery_expected)
                heavy = {"verify-code.yml": battery, "verify-docs.yml": "", "codeql.yml": analysis}
                answering: dict[str, list[str]] = {name: [] for name in REQUIRED_CHECKS}
                for workflow, jobs in workflows.items():
                    for key, body in jobs.items():
                        names = [n for n in check_names(body) if n in answering]
                        if names and runs_on_pull_request(body, heavy[workflow]):
                            for name in names:
                                answering[name].append(f"{workflow}:{key}")
                self.assertEqual(
                    answering,
                    {
                        "Portão do pull request": ["verify-code.yml:gate"],
                        "Verificações de documentação": ["verify-docs.yml:verify"],
                        "Análise CodeQL (csharp)": [f"codeql.yml:{analysis_job}"],
                        "Análise CodeQL (python)": [f"codeql.yml:{analysis_job}"],
                    },
                )
                code_jobs = workflows["verify-code.yml"]
                ran = {
                    name: "success" if runs_on_pull_request(code_jobs[name], battery) else "skipped"
                    for name in DISPENSABLE
                }
                self.assertEqual(gate("success", battery, **ran), 0)


if __name__ == "__main__":
    unittest.main()
