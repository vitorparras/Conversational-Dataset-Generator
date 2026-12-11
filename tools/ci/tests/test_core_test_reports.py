"""tools/ci/core_test_reports.sh: every test project of the solution left a TRX report."""

from __future__ import annotations

import tempfile
import unittest
from pathlib import Path

from . import support

SCRIPT = "core_test_reports.sh"
FOLDER = ".verify-code/core"
MISSING = "{}: projeto de teste da solução sem relatório em .verify-code/core"


def trx(project: str, separator: str = "/") -> str:
    code_base = separator.join(("", "w", "core", "tests", project, "bin", f"{project}.dll"))
    return (
        '<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">\n'
        f'  <TestDefinitions><UnitTest name="Zqx"><TestMethod codeBase="{code_base}" '
        'className="Zqx" name="Zqx" /></UnitTest></TestDefinitions>\n'
        "</TestRun>\n"
    )


class CoreTestReportsTests(unittest.TestCase):
    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        self.repo = Path(self._tmp.name)
        self.listed: list[str] = []
        self.reports = self.repo / FOLDER
        self.reports.mkdir(parents=True)

    def project(self, path: str, csproj: str = "<Project />\n") -> None:
        self.listed.append(path)
        file = self.repo / "core" / path
        file.parent.mkdir(parents=True, exist_ok=True)
        file.write_text(csproj, encoding="utf-8")

    def report(self, name: str, project: str, separator: str = "/") -> None:
        (self.reports / name).write_text(trx(project, separator), encoding="utf-8")

    def run_script(self) -> tuple[int, str]:
        projects = "".join(f'  <Project Path="{path}" />\n' for path in self.listed)
        (self.repo / "core" / "Core.slnx").write_text(
            f"<Solution>\n{projects}</Solution>\n", encoding="utf-8"
        )
        code, lines = support.run(SCRIPT, self.repo, FOLDER)
        return code, "\n".join(lines)

    def test_every_test_project_with_its_report_passes(self) -> None:
        self.project("src/Zqx.Core/Zqx.Core.csproj")
        self.project("tests/Alpha.Tests/Alpha.Tests.csproj")
        self.project("tests/Beta.Tests/Beta.Tests.csproj")
        self.report("a.trx", "Alpha.Tests")
        self.report("b.trx", "Beta.Tests", "\\")

        code, output = self.run_script()

        self.assertEqual(code, 0, output)
        self.assertIn("os 2 projetos de teste da solução deixaram relatório", output)

    def test_a_test_project_that_left_no_report_fails_by_name(self) -> None:
        self.project("tests/Alpha.Tests/Alpha.Tests.csproj")
        self.project("tests/Beta.Tests/Beta.Tests.csproj")
        self.project("tests/Gamma.Tests/Gamma.Tests.csproj")
        self.report("a.trx", "Alpha.Tests")

        code, output = self.run_script()

        self.assertEqual(code, 1, output)
        self.assertIn(MISSING.format("Beta.Tests"), output)
        self.assertIn(MISSING.format("Gamma.Tests"), output)
        self.assertNotIn("Alpha.Tests:", output)

    def test_a_project_that_says_it_is_no_test_project_is_not_asked(self) -> None:
        self.project("tests/Alpha.Tests/Alpha.Tests.csproj")
        self.project(
            "tests/Zqx.Support/Zqx.Support.csproj",
            "<Project>\n  <PropertyGroup>\n    <IsTestProject>false</IsTestProject>\n"
            "  </PropertyGroup>\n</Project>\n",
        )
        self.report("a.trx", "Alpha.Tests")

        code, output = self.run_script()

        self.assertEqual(code, 0, output)
        self.assertIn("os 1 projetos de teste da solução deixaram relatório", output)

    def test_a_report_named_like_another_project_does_not_stand_for_it(self) -> None:
        self.project("tests/Alpha.Tests/Alpha.Tests.csproj")
        self.project("tests/Alpha.Tests.Browser/Alpha.Tests.Browser.csproj")
        self.report("a.trx", "Alpha.Tests.Browser")

        code, output = self.run_script()

        self.assertEqual(code, 1, output)
        self.assertIn(MISSING.format("Alpha.Tests"), output)

    def test_a_report_in_a_subfolder_is_not_read(self) -> None:
        self.project("tests/Alpha.Tests/Alpha.Tests.csproj")
        (self.reports / "old").mkdir()
        (self.reports / "old" / "a.trx").write_text(trx("Alpha.Tests"), encoding="utf-8")

        code, output = self.run_script()

        self.assertEqual(code, 1, output)
        self.assertIn(MISSING.format("Alpha.Tests"), output)

    def test_no_report_at_all_fails_each_project(self) -> None:
        self.project("tests/Alpha.Tests/Alpha.Tests.csproj")
        self.reports.rmdir()

        code, output = self.run_script()

        self.assertEqual(code, 1, output)
        self.assertIn(MISSING.format("Alpha.Tests"), output)

    def test_a_solution_without_a_test_project_fails(self) -> None:
        self.project("src/Zqx.Core/Zqx.Core.csproj")

        code, output = self.run_script()

        self.assertEqual(code, 1, output)
        self.assertIn("core/Core.slnx não lista projeto de teste", output)


if __name__ == "__main__":
    unittest.main()
