"""Tests for the check that the reports of a test run say at least one test ran."""

from __future__ import annotations

import contextlib
import io
import tempfile
import unittest
from pathlib import Path

from .. import tests_ran

TRX = (
    '<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010"><Results>'
    "{}</Results></TestRun>"
)
JUNIT = "<testsuites><testsuite>{}</testsuite></testsuites>"
PASSED = '<UnitTestResult testName="Zqx.Passes" outcome="Passed" />'
FAILED = '<UnitTestResult testName="Zqx.Fails" outcome="Failed" />'
NOT_EXECUTED = '<UnitTestResult testName="Zqx.Skipped" outcome="NotExecuted" />'
CASE = '<testcase classname="zqx" name="test_passes" />'
FAILED_CASE = '<testcase classname="zqx" name="test_fails"><failure message="no" /></testcase>'
SKIPPED_CASE = '<testcase classname="zqx" name="test_skipped"><skipped message="off" /></testcase>'


class TestsRanTests(unittest.TestCase):
    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        self.folder = Path(self._tmp.name)

    def report(self, name: str, template: str, *entries: str) -> str:
        path = self.folder / name
        path.write_text(template.format("".join(entries)), encoding="utf-8")
        return str(path)

    def check(self, *paths: str) -> tuple[int, str]:
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            code = tests_ran.main(["zqx", *paths])
        return code, out.getvalue()

    def test_a_junit_report_with_a_test_that_ran_passes_saying_how_many(self) -> None:
        code, out = self.check(self.report("pytest.xml", JUNIT, CASE, SKIPPED_CASE))

        self.assertEqual(code, 0)
        self.assertIn("zqx: 1 teste(s) executado(s)", out)

    def test_a_junit_report_whose_tests_were_all_skipped_fails(self) -> None:
        code, out = self.check(self.report("pytest.xml", JUNIT, SKIPPED_CASE, SKIPPED_CASE))

        self.assertEqual(code, 1)
        self.assertIn("zqx: nenhum teste executado", out)

    def test_a_failed_junit_case_ran(self) -> None:
        code, out = self.check(self.report("pytest.xml", JUNIT, FAILED_CASE))

        self.assertEqual(code, 0)
        self.assertIn("zqx: 1 teste(s) executado(s)", out)

    def test_a_trx_report_counts_the_tests_that_ran_and_not_the_skipped(self) -> None:
        code, out = self.check(self.report("a.trx", TRX, PASSED, FAILED, NOT_EXECUTED))

        self.assertEqual(code, 0)
        self.assertIn("zqx: 2 teste(s) executado(s)", out)

    def test_trx_reports_whose_tests_were_all_skipped_fail(self) -> None:
        code, out = self.check(self.report("a.trx", TRX, NOT_EXECUTED), self.report("b.trx", TRX))

        self.assertEqual(code, 1)
        self.assertIn("zqx: nenhum teste executado", out)

    def test_one_report_with_a_test_that_ran_is_enough_for_all(self) -> None:
        code, out = self.check(self.report("a.trx", TRX), self.report("b.trx", TRX, PASSED))

        self.assertEqual(code, 0)
        self.assertIn("zqx: 1 teste(s) executado(s)", out)

    def test_a_report_that_does_not_exist_fails_naming_it(self) -> None:
        missing = str(self.folder / "*.trx")

        code, out = self.check(missing)

        self.assertEqual(code, 1)
        self.assertIn(f"zqx: sem relatório de teste em {missing}", out)

    def test_no_report_at_all_fails(self) -> None:
        code, out = self.check()

        self.assertEqual(code, 1)
        self.assertIn("zqx: nenhum relatório de teste", out)


if __name__ == "__main__":
    unittest.main()
