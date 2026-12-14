"""Tests for the scripts of tools/ci that run one step each (tools_tests, package and
offline_start): the command line they share, its report and exit codes, and the workflow lines
that call them."""

from __future__ import annotations

import contextlib
import inspect
import io
import re
import subprocess
import sys
import tempfile
import time
import unittest
from collections.abc import Callable
from pathlib import Path
from types import ModuleType
from unittest import mock

from ci import offline_start, package, tools_tests
from ci.mutation import mutation_service
from ci.shared import offline_containers, step
from ci.shared.common import Context, StepResult, failed, passed

from . import fakes

WORKFLOWS = fakes.CI.parents[1] / ".github"
WORKFLOW = WORKFLOWS / "workflows" / "verify-code.yml"
DOCS_WORKFLOW = WORKFLOWS / "workflows" / "verify-docs.yml"
PACKAGE_WORKFLOW = WORKFLOWS / "workflows" / "package.yml"
# each script, the function its main runs, the name it reports and the job that runs it
SCRIPTS: tuple[tuple[ModuleType, str, str, str], ...] = (
    (tools_tests, "run", tools_tests.NAME, "tools"),
    (package, "run", package.NAME, "package"),
    (offline_start, "run", offline_start.NAME, "offline_start"),
)
NIGHTLY = ("package", "offline_start")
# `[ ... ]` and `test ...` in command position; bash scripts use `[[ ... ]]`
OLD_CONDITION = re.compile(
    r"(?:^|[\s;&|(!{])\[\s|(?:^|[;&|(!{]|\b(?:if|elif|while|until|then|do|else))\s*test\s"
)
SLEEP_SECONDS = 0.01


def good(_ctx: Context) -> StepResult:
    return passed("good", "fine")


def bad(_ctx: Context) -> StepResult:
    return failed("bad", "broke")


def explode() -> None:
    raise RuntimeError("quebrou")


def broken(_ctx: Context) -> StepResult:
    explode()
    return passed("broken")


def slow(_ctx: Context) -> StepResult:
    time.sleep(SLEEP_SECONDS)
    return passed("slow")


def run_alone(run: Callable[[Context], StepResult], *argv: str) -> tuple[int, str]:
    buffer = io.StringIO()
    with contextlib.redirect_stdout(buffer):
        code = step.run_alone(run, list(argv), "um passo")
    return code, buffer.getvalue()


def script_path(module: ModuleType) -> str:
    return f"tools/ci/{module.__name__.rsplit('.', 1)[-1]}.py"


def gate_jobs(text: str) -> list[str]:
    needs = re.search(r"^    needs: \[([^\]]*)\]$", fakes.workflow_job(text, "gate"), re.MULTILINE)
    assert needs, "o job `gate` não tem `needs: [...]` numa linha só"
    return [job.strip() for job in needs.group(1).split(",")]


def bash_scripts() -> list[Path]:
    return sorted(
        path
        for path in fakes.CI.rglob("*.sh")
        if "bash" in path.read_text(encoding="utf-8").partition("\n")[0]
    )


def old_conditions(code: list[str]) -> list[str]:
    lines = [line for line in code if not line.lstrip().startswith("#")]
    return [line for line in lines if OLD_CONDITION.search(line)]


class StepCommandTests(unittest.TestCase):
    def test_a_failing_step_fails_the_command_and_is_named(self) -> None:
        code, output = run_alone(bad)

        self.assertEqual(code, 1)
        self.assertIn("FALHA  bad", output)
        self.assertIn("       broke", output)
        self.assertIn("FALHOU — 1 de 1 passos reprovaram: bad", output)

    def test_a_passing_step_exits_zero(self) -> None:
        code, output = run_alone(good)

        self.assertEqual(code, 0)
        self.assertIn("OK     good", output)
        self.assertIn("OK — 1 passos", output)

    def test_the_command_records_the_elapsed_time_of_the_step(self) -> None:
        reported: list[StepResult] = []

        def record(result: StepResult) -> int:
            reported.append(result)
            return 0

        with mock.patch.object(step, "report", side_effect=record):
            run_alone(slow)

        self.assertGreaterEqual(reported[0].elapsed, SLEEP_SECONDS)
        self.assertLess(reported[0].elapsed, SLEEP_SECONDS + 1)

    def test_the_base_reaches_the_step_and_without_it_there_is_none(self) -> None:
        bases: list[str | None] = []

        def record(ctx: Context) -> StepResult:
            bases.append(ctx.base)
            return passed("record")

        run_alone(record, "--base", "origin/x")
        run_alone(record)

        self.assertEqual(bases, ["origin/x", None])

    def test_the_step_runs_at_the_root_of_the_repository_and_writes_to_its_output(self) -> None:
        seen: list[Context] = []

        run_alone(lambda ctx: seen.append(ctx) or passed("seen"))

        self.assertEqual(seen[0].root, fakes.CI.parents[1])
        self.assertEqual(seen[0].out_dir, fakes.CI.parents[1] / ".verify-code")

    def test_a_defect_of_the_step_prints_an_error_line_and_fails(self) -> None:
        code, output = run_alone(broken)

        self.assertEqual(code, 1)
        self.assertIn("ERRO — defeito do passo", output)
        self.assertIn("RuntimeError: quebrou", output)

    def test_a_defect_names_the_step_that_broke_and_the_line_that_raised(self) -> None:
        _, output = run_alone(broken)

        here = "tools/ci/tests/test_scripts.py"
        raised = inspect.getsourcelines(explode)[1] + 1
        self.assertIn(f"{here} (broken)", output)
        self.assertIn(f"em {here}:{raised}:", output)

    def test_an_unknown_argument_is_a_usage_error(self) -> None:
        with (
            contextlib.redirect_stderr(io.StringIO()),
            self.assertRaises(SystemExit) as stopped,
        ):
            run_alone(good, "--step", "test_tools")

        self.assertEqual(stopped.exception.code, 2)

    def test_a_legacy_console_still_prints_a_character_it_cannot_encode(self) -> None:
        raw = io.BytesIO()
        console = io.TextIOWrapper(raw, encoding="cp1252")

        with mock.patch("sys.stdout", console):
            code = step.run_alone(lambda _ctx: failed("bad", "`a` → `b`"), [], "um passo")

        self.assertEqual(code, 1)
        console.flush()
        self.assertIn("`a` → `b`", raw.getvalue().decode("utf-8"))


class ScriptTests(unittest.TestCase):
    def test_each_script_runs_its_own_step_and_reports_it(self) -> None:
        for module, function, name, _ in SCRIPTS:
            with self.subTest(script=script_path(module)):
                ran = mock.Mock(return_value=failed(name, "broke"))
                buffer = io.StringIO()

                with mock.patch.object(module, function, ran), contextlib.redirect_stdout(buffer):
                    code = module.main(["--base", "origin/x"])

                self.assertEqual(code, 1)
                self.assertEqual(ran.call_args.args[0].base, "origin/x")
                self.assertIn(f"FALHA  {name}", buffer.getvalue())

    def test_each_script_finds_its_imports_without_the_repository_on_the_path(self) -> None:
        load = "import runpy, sys; runpy.run_path(sys.argv[1])"
        with tempfile.TemporaryDirectory() as elsewhere:
            for path in sorted(fakes.CI.glob("*.py")):
                with self.subTest(script=path.name):
                    loaded = subprocess.run(
                        [sys.executable, "-I", "-c", load, str(path)],
                        cwd=elsewhere,
                        capture_output=True,
                        text=True,
                        check=False,
                    )

                    self.assertEqual(loaded.returncode, 0, loaded.stderr)

    def test_the_images_of_the_offline_start_are_built_from_files_that_exist(self) -> None:
        for image in (offline_containers.BUILDER, offline_containers.RUNNER):
            dockerfile = fakes.CI.parents[1] / image.folder / str(image.dockerfile)
            with self.subTest(image=image.tag):
                self.assertTrue(dockerfile.is_file(), dockerfile)


class ShellScriptTests(unittest.TestCase):
    def test_each_bash_script_tests_conditions_with_double_brackets(self) -> None:
        scripts = bash_scripts()

        self.assertNotEqual(scripts, [])
        for path in scripts:
            with self.subTest(script=path.relative_to(fakes.CI).as_posix()):
                code = path.read_text(encoding="utf-8").splitlines()

                self.assertEqual(old_conditions(code), [])

    def test_the_old_forms_of_a_condition_are_told_from_the_double_brackets(self) -> None:
        old = [
            'if [ -f "$file" ]; then',
            'while [ "$n" -lt 3 ]; do',
            '[ -n "$pid" ] && kill "$pid"',
            'if test -f "$file"; then',
            '  test -n "$name" || exit 1',
            'ready && test "$code" -eq 0',
            'elif ! test -d "$dir"; then',
            'elif test -z "$dir"; then',
            'if ready; then test -s "$file"; fi',
            'for file in *; do test -s "$file"; done',
            'if ready; then :; else test -s "$file"; fi',
        ]
        new = [
            'if [[ -f "$file" ]]; then',
            'dotnet test --project "$project"',
            'echo "$name: dotnet test terminou com $code"',
            "run_test x",
            "tests=1",
            "# if [ -f file ]; then test it",
        ]

        self.assertEqual(old_conditions(old + new), old)


class WorkflowTests(unittest.TestCase):
    def setUp(self) -> None:
        self.text = WORKFLOW.read_text(encoding="utf-8")

    def test_each_script_runs_in_the_job_of_its_step(self) -> None:
        for module, _, _, job in SCRIPTS:
            with self.subTest(script=script_path(module)):
                self.assertIn(f"python {script_path(module)}", fakes.workflow_job(self.text, job))

    def test_the_gate_runs_the_tools_and_leaves_the_nightly_steps_out(self) -> None:
        gate = "".join(fakes.workflow_job(self.text, job) for job in gate_jobs(self.text))

        self.assertIn("tools/ci/tools_tests.py", gate)
        for job in NIGHTLY:
            with self.subTest(job=job):
                self.assertNotIn(job, gate_jobs(self.text))
                self.assertNotIn(f"tools/ci/{job}.py", gate)

    def test_workflow_repeats_the_package_step_without_network_nor_http_cache(self) -> None:
        job = fakes.workflow_job(self.text, "package")

        self.assertEqual(job.count("python tools/ci/package.py\n"), 2)
        self.assertIn("export HTTPS_PROXY=http://127.0.0.1:9 https_proxy=http://127.0.0.1:9", job)
        self.assertIn("NUGET_HTTP_CACHE_PATH:", job)

    def test_the_package_workflow_proves_the_package_with_the_same_script(self) -> None:
        text = PACKAGE_WORKFLOW.read_text(encoding="utf-8")

        self.assertIn("run: python tools/ci/package.py\n", text)

    def test_no_workflow_nor_action_calls_the_executor_that_left(self) -> None:
        for path in (*WORKFLOWS.glob("workflows/*.yml"), *WORKFLOWS.glob("actions/*/action.yml")):
            with self.subTest(path=path.name):
                text = path.read_text(encoding="utf-8")

                self.assertNotIn("tools/verify-code", text)
                self.assertNotIn("tools/ci/verify.py", text)
                self.assertNotIn("--step ", text)

    def test_docs_workflow_runs_only_the_tests_of_the_docs_verifier(self) -> None:
        text = DOCS_WORKFLOW.read_text(encoding="utf-8")

        self.assertIn("unittest discover -s tools/verify-docs", text)
        self.assertNotIn("discover -s tools ", text)
        self.assertNotIn("tools_tests.py", text)

    def test_workflow_runs_on_pull_requests_against_any_base(self) -> None:
        lines = self.text.splitlines()
        following = lines[lines.index("  pull_request:") + 1]

        self.assertNotIn("branches", following)

    def test_workflow_installs_the_linters_from_the_file_test_tools_names(self) -> None:
        self.assertIn(f"pip install -r {tools_tests.REQUIREMENTS}", self.text)

    def test_workflow_installs_uv_from_the_file_the_mutation_names(self) -> None:
        self.assertIn(f"pip install -r {mutation_service.REQUIREMENTS}", self.text)


if __name__ == "__main__":
    unittest.main()
