"""check.main with the steps replaced: the gate's steps in its order, the ones left to the CI, the
stop after a broken build, the exit code and the 40 lines."""

from __future__ import annotations

import contextlib
import io
import os
import shutil
import sys
import tempfile
import unittest
from collections.abc import Callable, Sequence
from pathlib import Path
from unittest import mock

import check

from ci.shared.common import CommandOutcome, Context, StepResult, failed, passed

from . import support

BASH = shutil.which("bash")


def fake(result: StepResult) -> Callable[..., StepResult]:
    return lambda *_args: result


def never(*_args: object) -> StepResult:
    raise AssertionError("a step left to the CI ran")


class CheckMainTests(unittest.TestCase):
    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        repo = Path(self._tmp.name) / "repo"
        repo.mkdir()
        self.repo = support.repository(repo)
        self.lock = Path(self._tmp.name) / "maquina.lock"
        for patcher in (
            mock.patch.object(check, "ROOT", self.repo),
            mock.patch.dict(os.environ, {"CDG_MACHINE_LOCK": str(self.lock)}),
        ):
            patcher.start()
            self.addCleanup(patcher.stop)
        self.built = passed("build_core", "ok")
        self.docs = passed("docs", "ok")
        self.ruff = passed("ruff_tools", "ok")
        self.left = {check.TOOLS_SUITE: ["tools_tests"]}
        self.titles = passed("titulos", "ok")
        self.scripts: list[str] = []
        self.calls: list[str] = []

    def scoped(self, name: str) -> Callable[..., StepResult]:
        def run(_ctx: Context, _reach: object) -> StepResult:
            self.calls.append(name)
            return self.built if name == "build_core" else passed(name, "ok")

        return run

    def ci_scripts(self, _text: str) -> list[str]:
        return self.scripts

    def left_to_ci(self, _text: str) -> dict[str, list[str]]:
        return self.left

    def unplaced(self, _text: str) -> list[str]:
        return []

    def run_main(self, *argv: str) -> tuple[int, list[str]]:
        out = io.StringIO()
        with (
            mock.patch.object(check, "left_to_ci", self.left_to_ci),
            mock.patch.object(check, "unplaced", self.unplaced),
            mock.patch.object(check.scope, "compute", return_value=mock.Mock()),
            mock.patch.dict(check.SCOPED, {name: self.scoped(name) for name in check.SCOPED}),
            mock.patch.object(check, "docs", fake(self.docs)),
            mock.patch.object(check, "ruff_tools", fake(self.ruff)),
            mock.patch.object(check.commit_titles, "run", fake(self.titles)),
            mock.patch.object(check, "gate_text", lambda: ""),
            mock.patch.object(check, "ci_scripts", self.ci_scripts),
            contextlib.redirect_stdout(out),
        ):
            code = check.main(["--base", "main", *argv])
        return code, out.getvalue().splitlines()

    def test_every_step_passing_exits_zero(self) -> None:
        code, lines = self.run_main()

        self.assertEqual(0, code)
        self.assertIn("tudo certo", lines[-1])

    def test_the_dotnet_steps_run_first_then_the_docs_the_ruff_and_the_titles(self) -> None:
        _, lines = self.run_main()

        ran = [line.split()[1] for line in lines if line.startswith(("ok", "FALHA"))]
        expected = ["build_core", "test_core", "format_core", "docs", "ruff_tools", "titulos"]
        self.assertEqual(expected, ran)

    def test_the_ruff_of_the_tools_failing_fails_the_check(self) -> None:
        self.ruff = failed("ruff_tools", "tools/dev/check.py:1:1: E501")

        code, lines = self.run_main()

        self.assertEqual(1, code)
        self.assertIn("reprovado em ruff_tools", lines[-1])

    def test_a_commit_title_out_of_the_rule_fails_the_check(self) -> None:
        self.titles = failed("titulos", "fora do Conventional Commits: ajusta sem tipo")

        code, lines = self.run_main()

        self.assertEqual(1, code)
        self.assertIn("reprovado em titulos", lines[-1])

    def test_the_browser_job_is_named_as_left_to_the_ci(self) -> None:
        _, lines = self.run_main()

        self.assertTrue(any(line.startswith("na CI") and "browser" in line for line in lines))

    def test_the_semgrep_job_is_named_as_left_to_the_ci(self) -> None:
        _, lines = self.run_main()

        named = [line for line in lines if line.startswith("na CI") and "static_analysis" in line]
        self.assertEqual(1, len(named))
        self.assertIn(check.PINNED, named[0])

    def test_the_dotnet_steps_run_over_the_projects_the_diff_reaches_before_the_gate(
        self,
    ) -> None:
        self.run_main()

        self.assertEqual(["build_core", "test_core", "format_core"], self.calls)

    def test_a_step_left_to_the_ci_does_not_run_and_is_named_with_why(self) -> None:
        code, lines = self.run_main()

        self.assertEqual(0, code)
        left = [line for line in lines if line.startswith("na CI") and "core_tests" in line]
        self.assertEqual(1, len(left))
        self.assertIn("banco", left[0])

    def test_a_broken_build_stops_the_tests_and_the_format_and_fails_them(self) -> None:
        self.built = failed("build_core", "A não compila:")

        code, lines = self.run_main()

        self.assertEqual(1, code)
        self.assertEqual(["build_core"], self.calls)
        self.assertIn("reprovado em build_core, test_core, format_core", lines[-1])

    def test_a_script_of_the_gate_left_to_the_ci_does_not_run_and_is_named_with_why(self) -> None:
        code, lines = self.run_main()

        self.assertEqual(0, code)
        self.assertIn(f"na CI  tools_tests: {check.TOOLS_SUITE}", lines)

    def test_a_long_report_is_cut_to_40_lines_and_points_to_the_log(self) -> None:
        self.docs = failed("docs", *[f"erro {n}" for n in range(80)])

        code, lines = self.run_main()

        self.assertEqual(1, code)
        self.assertEqual(check.REPORT_LINES, len(lines))
        self.assertIn(check.LOG, lines[-2])
        self.assertIn("reprovado em docs", lines[-1])
        self.assertGreater(
            len((self.repo / check.LOG).read_text(encoding="utf-8").splitlines()), 80
        )

    def test_a_missing_base_fails_at_once_naming_the_fix(self) -> None:
        code, lines = self.run_main("--base", "origin/nada")

        self.assertEqual(1, code)
        self.assertIn("git fetch origin main", "\n".join(lines))

    def test_a_machine_that_stays_busy_becomes_a_failed_step(self) -> None:
        with mock.patch.object(
            check.machine_lock, "machine_lock", side_effect=TimeoutError("ocupada")
        ):
            code, lines = self.run_main()

        self.assertEqual(1, code)
        self.assertIn("reprovado em trava", lines[-1])

    def script(self, name: str, body: str) -> str:
        path = f"tools/ci/{name}.sh"
        (self.repo / "tools" / "ci").mkdir(parents=True, exist_ok=True)
        (self.repo / path).write_text(body, encoding="utf-8", newline="\n")
        return path

    @unittest.skipIf(BASH is None, "bash is needed to run the scripts as the CI does")
    def test_the_ci_scripts_run_after_the_dotnet_steps_and_before_the_docs(self) -> None:
        self.scripts = [self.script("first", 'echo "base $1"\n'), self.script("second", "true\n")]

        code, lines = self.run_main()

        ran = [line.split()[1] for line in lines if line.startswith(("ok", "FALHA"))]
        self.assertEqual(0, code)
        self.assertEqual(["first", "second", "docs"], ran[3:6])
        self.assertTrue(any("first" in line and "base main" in line for line in lines))

    @unittest.skipIf(BASH is None, "bash is needed to run the scripts as the CI does")
    def test_a_failing_ci_script_fails_the_check_and_names_it(self) -> None:
        self.scripts = [self.script("refuses", 'echo "commit com atribuição"; exit 1\n')]

        code, lines = self.run_main()

        self.assertEqual(1, code)
        self.assertIn("reprovado em refuses", lines[-1])
        self.assertTrue(any("commit com atribuição" in line for line in lines))


class RuffToolsTests(unittest.TestCase):
    def setUp(self) -> None:
        self.commands: list[list[str]] = []

    def context(self, *outcomes: CommandOutcome) -> Context:
        pending = list(outcomes)

        def run(command: Sequence[str], _cwd: Path) -> CommandOutcome:
            self.commands.append(list(command))
            return pending.pop(0)

        return Context(Path("repo"), Path("out"), run)

    def test_the_format_and_the_check_of_the_ci_run_over_the_tools(self) -> None:
        result = check.ruff_tools(self.context(CommandOutcome(True, ""), CommandOutcome(True, "")))

        ruff = [sys.executable, "-m", "ruff"]
        config = ["--config", "ruff.toml", "tools"]
        self.assertTrue(result.ok)
        expected = [[*ruff, "format", "--check", *config], [*ruff, "check", *config]]
        self.assertEqual(expected, self.commands)

    def test_a_file_out_of_the_format_fails_naming_it_and_the_check_still_runs(self) -> None:
        unformatted = CommandOutcome(False, "Would reformat: tools/dev/x.py")

        result = check.ruff_tools(self.context(unformatted, CommandOutcome(True, "")))

        self.assertFalse(result.ok)
        self.assertIn("Would reformat: tools/dev/x.py", "\n".join(result.details))
        self.assertEqual(2, len(self.commands))

    def test_a_finding_of_the_check_fails_naming_it(self) -> None:
        finding = CommandOutcome(False, "tools/dev/x.py:3:1: F401 unused")

        result = check.ruff_tools(self.context(CommandOutcome(True, ""), finding))

        self.assertFalse(result.ok)
        self.assertIn("tools/dev/x.py:3:1: F401 unused", "\n".join(result.details))

    def test_both_failing_report_the_findings_of_each(self) -> None:
        unformatted = CommandOutcome(False, "Would reformat: tools/dev/x.py")
        finding = CommandOutcome(False, "tools/dev/y.py:3:1: F401 unused")

        result = check.ruff_tools(self.context(unformatted, finding))

        shown = "\n".join(result.details)
        self.assertIn("Would reformat: tools/dev/x.py", shown)
        self.assertIn("tools/dev/y.py:3:1: F401 unused", shown)


class GateTextTests(unittest.TestCase):
    def test_every_job_the_check_names_as_ci_only_is_needed_by_the_real_gate(self) -> None:
        jobs = check.gate_jobs(check.gate_text())

        self.assertEqual([], [job for job in check.CI_JOBS if job not in jobs])

    def test_every_script_the_check_leaves_to_the_ci_is_in_the_real_gate(self) -> None:
        left = check.left_to_ci(check.gate_text())

        self.assertEqual({check.TOOLS_SUITE: ["tools_tests"]}, left)

    def test_every_python_script_of_the_real_gate_has_a_place_in_the_check(self) -> None:
        self.assertEqual([], check.unplaced(check.gate_text()))


class WorkflowJobsTests(unittest.TestCase):
    def test_the_scripts_left_to_the_ci_are_read_from_the_jobs_the_gate_needs(self) -> None:
        text = (
            "jobs:\n"
            "  early:\n"
            "    steps:\n"
            "      - run: python tools/ci/tools_tests.py\n"
            "  night:\n"
            "    steps:\n"
            "      - run: python tools/ci/tools_tests.py\n"
            "  late:\n"
            "    steps:\n"
            "      - run: python tools/ci/floors.py x\n"
            "  gate:\n"
            "    needs: [early, late]\n"
        )

        self.assertEqual({check.TOOLS_SUITE: ["tools_tests"]}, check.left_to_ci(text))

    def test_a_job_with_a_hyphen_ends_the_job_before_it(self) -> None:
        text = (
            "jobs:\n"
            "  early:\n"
            "    steps:\n"
            "      - run: bash tools/ci/early.sh\n"
            "  night-run:\n"
            "    steps:\n"
            "      - run: bash tools/ci/night.sh\n"
            "  gate:\n"
            "    needs: [early]\n"
        )

        self.assertEqual(["tools/ci/early.sh"], check.ci_scripts(text))

    def test_a_needs_over_several_lines_is_an_error_not_an_empty_gate(self) -> None:
        text = "jobs:\n  early:\n    steps: []\n  gate:\n    needs:\n      - early\n"

        with self.assertRaisesRegex(ValueError, "needs"):
            check.gate_jobs(text)

    def test_a_job_the_gate_needs_that_does_not_exist_is_an_error(self) -> None:
        text = "jobs:\n  gate:\n    needs: [ghost]\n"

        with self.assertRaisesRegex(ValueError, "ghost"):
            check.ci_scripts(text)

    def test_a_key_outside_jobs_is_not_read_as_a_job(self) -> None:
        text = (
            "on:\n  gate:\n    needs: [early]\n"
            "jobs:\n  early:\n    steps: []\n  gate:\n    needs: []\n"
        )

        self.assertEqual([], check.gate_jobs(text))

    def test_a_python_script_of_the_gate_with_no_place_in_the_check_is_named(self) -> None:
        text = (
            "jobs:\n"
            "  early:\n"
            "    steps:\n"
            "      - run: python tools/ci/new_step.py --base x\n"
            "      - run: python tools/ci/tools_tests.py\n"
            "      - run: python tools/ci/floors.py x\n"
            "  night:\n"
            "    steps:\n"
            "      - run: python tools/ci/night_step.py\n"
            "  gate:\n"
            "    needs: [early]\n"
        )

        self.assertEqual(["tools/ci/new_step.py"], check.unplaced(text))

    def test_a_python_script_called_with_an_option_before_its_path_is_named_too(self) -> None:
        text = (
            "jobs:\n"
            "  early:\n"
            "    steps:\n"
            "      - run: python3 -u tools/ci/new_step.py\n"
            "      - run: python -X utf8 -u tools/ci/other_step.py --base x\n"
            "  gate:\n"
            "    needs: [early]\n"
        )

        self.assertEqual(["tools/ci/new_step.py", "tools/ci/other_step.py"], check.unplaced(text))


class GateRunTests(unittest.TestCase):
    """gate_run alone: the scoped steps, the scripts, the left to the CI and a new python step."""

    TEXT = (
        "jobs:\n"
        "  early:\n"
        "    steps:\n"
        "      - run: bash tools/ci/one.sh origin/x\n"
        "      - run: python tools/ci/tools_tests.py\n"
        "  gate:\n"
        "    needs: [early]\n"
    )

    def setUp(self) -> None:
        self.built = passed(check.dotnet_steps.BUILD, "ok")
        self.ran: list[str] = []
        self.text = self.TEXT

    def scoped(self, name: str) -> Callable[..., StepResult]:
        def run(_ctx: Context, _reach: object) -> StepResult:
            self.ran.append(name)
            return self.built if name == check.dotnet_steps.BUILD else passed(name, "ok")

        return run

    def script(self, _ctx: Context, path: str) -> StepResult:
        self.ran.append(path)
        return passed(path.rsplit("/", 1)[-1].removesuffix(".sh"), "ok")

    def gate_run(self) -> tuple[list[StepResult], dict[str, list[str]]]:
        with (
            mock.patch.object(check.scope, "compute", return_value=mock.Mock()),
            mock.patch.dict(check.SCOPED, {name: self.scoped(name) for name in check.SCOPED}),
            mock.patch.object(check, "gate_text", lambda: self.text),
            mock.patch.object(check, "ci_script", self.script),
        ):
            return check.gate_run(mock.Mock(spec=Context))

    def test_the_scoped_steps_run_in_order_then_the_scripts_of_the_gate(self) -> None:
        results, _ = self.gate_run()

        build, tests, form = (
            check.dotnet_steps.BUILD,
            check.dotnet_steps.TESTS,
            check.dotnet_steps.FORMAT,
        )
        self.assertEqual([build, tests, form, "tools/ci/one.sh"], self.ran)
        self.assertEqual([build, tests, form, "one"], [result.name for result in results])
        self.assertTrue(all(result.ok for result in results))

    def test_the_scripts_and_the_jobs_left_to_the_ci_are_named_by_reason(self) -> None:
        _, left = self.gate_run()

        self.assertEqual(["tools_tests"], left[check.TOOLS_SUITE])
        named = [name for names in left.values() for name in names]
        self.assertEqual(sorted(["tools_tests", *check.CI_JOBS]), sorted(named))

    def test_a_broken_build_fails_the_tests_and_the_format_without_running_them(self) -> None:
        self.built = failed(check.dotnet_steps.BUILD, "A não compila:")

        results, _ = self.gate_run()

        self.assertNotIn(check.dotnet_steps.TESTS, self.ran)
        self.assertNotIn(check.dotnet_steps.FORMAT, self.ran)
        self.assertEqual([False, False, False, True], [result.ok for result in results[:4]])
        self.assertIn("o build falhou", results[1].details[0])

    def test_a_new_python_script_of_the_gate_fails_naming_it(self) -> None:
        self.text = self.TEXT.replace(
            "      - run: python tools/ci/tools_tests.py\n",
            "      - run: python tools/ci/tools_tests.py\n      - run: python tools/ci/novo.py\n",
        )

        results, _ = self.gate_run()

        self.assertFalse(results[-1].ok)
        self.assertEqual("portao", results[-1].name)
        self.assertIn("tools/ci/novo.py", "\n".join(results[-1].details))


class CiScriptsTests(unittest.TestCase):
    def test_the_scripts_are_read_from_the_jobs_the_gate_needs_in_its_order(self) -> None:
        text = (
            "jobs:\n"
            "  late:\n"
            "    steps:\n"
            "      - run: bash tools/ci/late.sh origin/x\n"
            "  night:\n"
            "    steps:\n"
            "      - run: bash tools/ci/night.sh\n"
            "  early:\n"
            "    steps:\n"
            "      - run: bash tools/ci/one.sh origin/x\n"
            "      - run: bash tools/ci/two.sh origin/x\n"
            "  gate:\n"
            "    needs: [early, late]\n"
        )

        self.assertEqual(
            ["tools/ci/one.sh", "tools/ci/two.sh", "tools/ci/late.sh"], check.ci_scripts(text)
        )

    def test_the_gate_runs_these_scripts_here_and_leaves_the_core_tests_to_the_ci(self) -> None:
        self.assertEqual(
            [
                "tools/ci/secrets.sh",
                "tools/ci/ai_attribution.sh",
                "tools/ci/migration_order.sh",
            ],
            check.ci_scripts(check.gate_text()),
        )
