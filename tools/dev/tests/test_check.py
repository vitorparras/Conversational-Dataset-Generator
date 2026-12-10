"""check.main with the steps replaced: the gate's steps in its order, the ones left to the CI, the
stop after a broken build, the exit code and the 40 lines."""

from __future__ import annotations

import contextlib
import io
import os
import tempfile
import unittest
from collections.abc import Callable
from pathlib import Path
from unittest import mock

import check

from steps.common import Context, StepResult, failed, passed

from . import support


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
        self.size = passed("pr_size", "ok")
        self.titles = passed("titulos", "ok")
        self.calls: list[str] = []

    def scoped(self, name: str) -> Callable[..., StepResult]:
        def run(_ctx: Context, _reach: object) -> StepResult:
            self.calls.append(name)
            return self.built if name == "build_core" else passed(name, "ok")

        return run

    def gate(self, _text: str) -> tuple[check.verify.StepSpec, ...]:
        spec = check.verify.StepSpec
        return (
            spec("build_core", never),
            spec("test_core", never),
            spec("test_core_database", never),
            spec("format_core", never),
            spec("pr_size", lambda ctx: self.size, needs_base=True),
        )

    def run_main(self, *argv: str) -> tuple[int, list[str]]:
        out = io.StringIO()
        with (
            mock.patch.object(check.verify, "gate_steps", self.gate),
            mock.patch.object(check.scope, "compute", return_value=mock.Mock()),
            mock.patch.dict(check.SCOPED, {name: self.scoped(name) for name in check.SCOPED}),
            mock.patch.object(check, "docs", fake(self.docs)),
            mock.patch.object(check.commit_titles, "run", fake(self.titles)),
            mock.patch.object(check, "gate_text", lambda: ""),
            contextlib.redirect_stdout(out),
        ):
            code = check.main(["--base", "main", *argv])
        return code, out.getvalue().splitlines()

    def test_every_step_passing_exits_zero(self) -> None:
        code, lines = self.run_main()

        self.assertEqual(0, code)
        self.assertIn("tudo certo", lines[-1])

    def test_the_gate_steps_run_in_the_gate_order_then_the_docs_and_the_titles(self) -> None:
        _, lines = self.run_main()

        ran = [line.split()[1] for line in lines if line.startswith(("ok", "FALHA"))]
        expected = ["build_core", "test_core", "format_core", "pr_size", "docs", "titulos"]
        self.assertEqual(expected, ran)

    def test_a_commit_title_out_of_the_rule_fails_the_check(self) -> None:
        self.titles = failed("titulos", "fora do Conventional Commits: ajusta sem tipo")

        code, lines = self.run_main()

        self.assertEqual(1, code)
        self.assertIn("reprovado em titulos", lines[-1])

    def test_the_browser_job_is_named_as_left_to_the_ci(self) -> None:
        _, lines = self.run_main()

        self.assertTrue(any(line.startswith("na CI") and "browser" in line for line in lines))

    def test_the_dotnet_steps_run_over_the_projects_the_diff_reaches(self) -> None:
        self.run_main()

        self.assertEqual(["build_core", "test_core", "format_core"], self.calls)

    def test_a_step_left_to_the_ci_does_not_run_and_is_named_with_why(self) -> None:
        code, lines = self.run_main()

        self.assertEqual(0, code)
        left = [line for line in lines if "test_core_database" in line]
        self.assertEqual(1, len(left))
        self.assertIn("banco", left[0])

    def test_a_broken_build_stops_the_tests_and_the_format_and_fails_them(self) -> None:
        self.built = failed("build_core", "A não compila:")

        code, lines = self.run_main()

        self.assertEqual(1, code)
        self.assertEqual(["build_core"], self.calls)
        self.assertIn("reprovado em build_core, test_core, format_core", lines[-1])

    def test_one_failed_step_exits_non_zero_and_names_it(self) -> None:
        self.size = failed("pr_size", "passou do teto")

        code, lines = self.run_main()

        self.assertEqual(1, code)
        self.assertIn("reprovado em pr_size", lines[-1])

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


class GateTextTests(unittest.TestCase):
    def test_every_job_the_check_names_as_ci_only_is_needed_by_the_real_gate(self) -> None:
        jobs = check.verify.gate_jobs(check.gate_text())

        self.assertEqual([], [job for job in check.CI_JOBS if job not in jobs])

    def test_every_step_the_check_runs_apart_or_leaves_to_the_ci_is_in_the_real_gate(self) -> None:
        gate = [spec.name for spec in check.verify.gate_steps(check.gate_text())]

        apart = [*check.SCOPED, *check.IN_CI]
        self.assertEqual([], [name for name in apart if name not in gate])
