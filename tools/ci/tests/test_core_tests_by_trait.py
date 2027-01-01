"""tools/ci/core_tests_by_trait.sh: the projects it tests and its verdict, by a fake dotnet."""

from __future__ import annotations

import os
import re
import tempfile
import unittest
from pathlib import Path

from . import support

SCRIPT = "core_tests_by_trait.sh"
FACT = "    [Fact]\n    public void Zqx() { }\n"
DATABASE_TEST = re.compile(r"\[Database(?:Fact|Theory)\b")
DATABASE_MARK = '[Trait("Category", "Database")]'


def marked(category: str) -> str:
    return f'[Trait("Category", "{category}")]\npublic class ZqxTests\n{{\n{FACT}}}\n'


def tested(call: str) -> str:
    return re.findall(r"--project core/tests/([^/]+)/", call)[0]


class CoreTestsByTraitTests(unittest.TestCase):
    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        root = Path(self._tmp.name)
        self.repo = root / "repo"
        self.tools = root / "bin"
        self.tools.mkdir()
        self.calls = root / "calls"
        self.events = root / "events"
        self.meet = ""
        self.codes = root / "codes"
        self.codes.write_text("", encoding="utf-8")
        fake = self.tools / "dotnet"
        fake.write_text(
            "#!/usr/bin/env bash\n"
            'echo "$*" >> "$DOTNET_CALLS"\n'
            'for a in "$@"; do case $a in *.csproj) p=${a##*/}; p=${p%.csproj};; esac; done\n'
            'code=$(awk -v p="$p" \'$1 == p { print $2 }\' "$DOTNET_CODES")\n'
            'echo "start $p" >> "$DOTNET_EVENTS"\n'
            # with DOTNET_MEET=n, a run ends only after n runs started: a serial script times out
            "for _ in $(seq 200); do\n"
            '  [ "$(grep -c start "$DOTNET_EVENTS")" -ge "${DOTNET_MEET:-0}" ] && break\n'
            "  sleep 0.1\n"
            "done\n"
            '[ "$(grep -c start "$DOTNET_EVENTS")" -ge "${DOTNET_MEET:-0}" ] || code=3\n'
            'echo "end $p" >> "$DOTNET_EVENTS"\n'
            'exit "${code:-0}"\n',
            encoding="utf-8",
            newline="\n",
        )
        fake.chmod(0o755)
        # One project at a time, so the test that runs every project after a failure does not
        # pass by the luck of the processors of the machine.
        self.processors(1)

    def processors(self, count: int) -> None:
        nproc = self.tools / "nproc"
        nproc.write_text(f"#!/usr/bin/env bash\necho {count}\n", encoding="utf-8", newline="\n")
        nproc.chmod(0o755)

    def project(self, name: str, source: str, csproj: bool = True) -> None:
        folder = self.repo / "core" / "tests" / name
        folder.mkdir(parents=True, exist_ok=True)
        (folder / f"{len(list(folder.glob('*.cs')))}.cs").write_text(source, encoding="utf-8")
        if csproj:
            (folder / f"{name}.csproj").write_text("<Project />\n", encoding="utf-8")

    def exits(self, **codes: int) -> None:
        lines = "".join(f"{name.replace('_', '.')} {code}\n" for name, code in codes.items())
        self.codes.write_text(lines, encoding="utf-8")

    def run_script(self, *args: str) -> tuple[int, list[str], list[str]]:
        env = {
            **os.environ,
            "PATH": f"{self.tools}{os.pathsep}{os.environ['PATH']}",
            "DOTNET_CALLS": str(self.calls),
            "DOTNET_CODES": str(self.codes),
            "DOTNET_EVENTS": str(self.events),
            "DOTNET_MEET": self.meet,
        }
        code, output = support.run(SCRIPT, self.repo, *args, env=env)
        calls = self.calls.read_text(encoding="utf-8").splitlines() if self.calls.exists() else []
        return code, output, calls

    def test_only_projects_with_a_test_file_marked_with_the_category_are_tested(self) -> None:
        self.project("Zqx.A.Tests", marked("Database"))
        self.project("Zqx.B.Tests", f"public class Plain\n{{\n{FACT}}}\n")
        self.project("Zqx.C.Tests", '[Trait("Category", "Database")]\npublic class NoTests { }\n')
        self.project("fixtures", marked("Database"), csproj=False)

        code, _, calls = self.run_script("Database", "out/core-database")

        self.assertEqual(code, 0)
        self.assertEqual(len(calls), 1)
        self.assertIn("--project core/tests/Zqx.A.Tests/Zqx.A.Tests.csproj", calls[0])

    def test_each_run_takes_its_category_alone_strictly_with_both_reports_in_the_folder(
        self,
    ) -> None:
        self.project("Zqx.A.Tests", marked("Database"))

        _, _, calls = self.run_script("Database", "out/core-database")

        for argument in (
            "--no-build",
            "--coverage --coverage-output-format cobertura",
            "--report-xunit-trx",
            "--filter-trait Category=Database",
            "--filter-not-trait Category=RealService",
            "--zero-tests-policy strict",
            "--results-directory out/core-database",
        ):
            with self.subTest(argument=argument):
                self.assertIn(argument, calls[0])
        self.assertNotIn("--ignore-exit-code", calls[0])

    def test_the_real_service_run_does_not_leave_its_own_category_out(self) -> None:
        self.project("Zqx.A.Tests", marked("RealService"))

        _, _, calls = self.run_script("RealService", "out/real-service", "algum")

        self.assertIn("--filter-trait Category=RealService", calls[0])
        self.assertNotIn("--filter-not-trait", calls[0])

    def test_every_project_runs_even_after_one_fails(self) -> None:
        for name in ("Zqx.A.Tests", "Zqx.B.Tests", "Zqx.C.Tests"):
            self.project(name, marked("Database"))
        self.exits(Zqx_A_Tests=2)

        code, output, calls = self.run_script("Database", "out")

        self.assertEqual(code, 1)
        self.assertEqual(len(calls), 3)
        self.assertIn("Zqx.A.Tests: dotnet test terminou com 2", output)

    def test_with_more_processors_a_failed_project_still_fails_the_run(self) -> None:
        for name in ("Zqx.A.Tests", "Zqx.B.Tests", "Zqx.C.Tests"):
            self.project(name, marked("Database"))
        self.processors(2)
        self.exits(Zqx_B_Tests=2)

        code, output, calls = self.run_script("Database", "out")

        self.assertEqual(code, 1)
        self.assertEqual(len(calls), 3)
        self.assertIn("Zqx.B.Tests: dotnet test terminou com 2", output)
        self.assertNotIn("Category=Database: testes executados em 2 projeto(s)", output)

    def test_with_more_processors_as_many_projects_run_side_by_side(self) -> None:
        for name in ("Zqx.A.Tests", "Zqx.B.Tests", "Zqx.C.Tests"):
            self.project(name, marked("Database"))
        self.processors(2)
        self.meet = "2"

        code, output, calls = self.run_script("Database", "out")

        self.assertEqual(code, 0)
        self.assertEqual(len(calls), 3)
        self.assertIn("Category=Database: testes executados em 3 projeto(s)", output)
        # two start before either ends: the fake holds each run until two started
        self.assertEqual(
            [line.split()[0] for line in self.events.read_text(encoding="utf-8").splitlines()][:3],
            ["start", "start", "end"],
        )

    def test_a_marked_folder_without_its_project_fails_before_any_run(self) -> None:
        self.project("Zqx.A.Tests", marked("Database"))
        self.project("Zqx.B.Tests", marked("Database"), csproj=False)

        code, output, calls = self.run_script("Database", "out")

        self.assertEqual(code, 1)
        self.assertEqual(calls, [])
        self.assertIn(
            "core/tests/Zqx.B.Tests tem teste marcado Category=Database"
            " e não tem Zqx.B.Tests.csproj",
            output,
        )

    def test_a_project_that_ran_no_test_of_the_category_fails_the_run(self) -> None:
        self.project("Zqx.A.Tests", marked("Database"))
        self.project("Zqx.B.Tests", marked("Database"))
        self.exits(Zqx_B_Tests=8)

        code, output, _ = self.run_script("Database", "out")

        self.assertEqual(code, 1)
        self.assertTrue(any("Zqx.B.Tests" in line for line in output))

    def test_the_legs_together_run_every_project_once_a_new_one_too(self) -> None:
        names = [
            "Zqx.A.Tests",
            "Zqx.Host.Tests",
            "Zqx.Host.Tests.New",
            "Zqx.New.Tests",
            "Zqx.S",  # part of the name of another is not that other
            "Zqx.S.Tests",
        ]
        for name in names:
            self.project(name, marked("Database"))

        first, _, host = self.run_script("Database", "out", "apenas", "Zqx.Host.Tests")
        # the file of calls keeps those of the legs before
        second, _, own = self.run_script("Database", "out", "apenas", "Zqx.S.Tests")
        third, _, every = self.run_script("Database", "out", "exceto", "Zqx.Host.Tests Zqx.S.Tests")

        self.assertEqual((first, second, third), (0, 0, 0))
        self.assertEqual([tested(call) for call in host], ["Zqx.Host.Tests"])
        self.assertEqual([tested(call) for call in own], ["Zqx.Host.Tests", "Zqx.S.Tests"])
        self.assertEqual(sorted(tested(call) for call in every), names)

    def test_a_leg_fails_when_a_project_of_it_ran_no_test(self) -> None:
        self.project("Zqx.A.Tests", marked("Database"))
        self.project("Zqx.B.Tests", marked("Database"))
        self.project("Zqx.Host.Tests", marked("Database"))
        self.exits(Zqx_B_Tests=8, Zqx_Host_Tests=8)

        for pick in ("apenas", "exceto"):
            with self.subTest(pick=pick):
                code, _, _ = self.run_script("Database", "out", pick, "Zqx.Host.Tests")

                self.assertEqual(code, 1)

    def test_a_leg_of_a_project_with_no_marked_test_fails(self) -> None:
        self.project("Zqx.A.Tests", marked("Database"))

        for pick in ("apenas", "exceto"):
            with self.subTest(pick=pick):
                code, output, calls = self.run_script("Database", "out", pick, "Zqx.Gone.Tests")

                self.assertEqual((code, calls), (1, []))
                self.assertIn("Zqx.Gone.Tests não tem teste marcado Category=Database", output)

    def test_the_rest_fails_when_any_one_of_the_projects_it_leaves_out_is_gone(self) -> None:
        self.project("Zqx.A.Tests", marked("Database"))
        self.project("Zqx.Host.Tests", marked("Database"))

        # "Zqx.Host" is gone too, though a project has it as part of its name
        for gone in ("Zqx.Gone.Tests", "Zqx.Host"):
            for named in (f"Zqx.Host.Tests {gone}", f"{gone} Zqx.Host.Tests"):
                with self.subTest(named=named):
                    code, output, calls = self.run_script("Database", "out", "exceto", named)

                    self.assertEqual((code, calls), (1, []))
                    self.assertIn(f"{gone} não tem teste marcado Category=Database", output)

    def test_a_leg_runs_every_project_named_for_it(self) -> None:
        for name in ("Zqx.A.Tests", "Zqx.B.Tests", "Zqx.C.Tests"):
            self.project(name, marked("Database"))

        code, _, calls = self.run_script("Database", "out", "apenas", "Zqx.A.Tests Zqx.C.Tests")

        self.assertEqual(code, 0)
        self.assertEqual([tested(call) for call in calls], ["Zqx.A.Tests", "Zqx.C.Tests"])

    def test_a_leg_with_no_project_named_fails_before_any_run(self) -> None:
        self.project("Zqx.A.Tests", marked("Database"))

        code, _, calls = self.run_script("Database", "out", "exceto")

        self.assertNotEqual(code, 0)
        self.assertEqual(calls, [])

    def test_with_algum_a_project_without_tests_run_is_tolerated_if_another_ran(self) -> None:
        self.project("Zqx.A.Tests", marked("RealService"))
        self.project("Zqx.B.Tests", marked("RealService"))
        self.exits(Zqx_B_Tests=8)

        code, _, _ = self.run_script("RealService", "out", "algum")

        self.assertEqual(code, 0)

    def test_with_algum_the_run_still_fails_when_no_project_ran_a_test(self) -> None:
        self.project("Zqx.A.Tests", marked("RealService"))
        self.project("Zqx.B.Tests", marked("RealService"))
        self.exits(Zqx_A_Tests=8, Zqx_B_Tests=8)

        code, output, _ = self.run_script("RealService", "out", "algum")

        self.assertEqual(code, 1)
        self.assertTrue(any("nenhum teste Category=RealService executou" in s for s in output))

    def test_with_algum_a_failed_test_still_fails_the_run(self) -> None:
        self.project("Zqx.A.Tests", marked("RealService"))
        self.project("Zqx.B.Tests", marked("RealService"))
        self.exits(Zqx_B_Tests=2)

        code, _, _ = self.run_script("RealService", "out", "algum")

        self.assertEqual(code, 1)

    def test_no_project_marked_with_the_category_fails(self) -> None:
        self.project("Zqx.A.Tests", f"public class Plain\n{{\n{FACT}}}\n")

        code, output, calls = self.run_script("Database", "out")

        self.assertEqual(code, 1)
        self.assertEqual(calls, [])
        self.assertTrue(any("nenhum projeto" in line for line in output))


class DatabaseMarkTests(unittest.TestCase):
    def test_every_core_test_file_with_a_database_test_carries_the_database_mark(self) -> None:
        """The run with the database takes only marked files: an unmarked one runs without it."""
        tests = support.CI.parents[1] / "core" / "tests"
        unmarked = [
            path.relative_to(tests).as_posix()
            for path in sorted(tests.rglob("*.cs"))
            if not {"bin", "obj"} & set(path.parts)
            and DATABASE_TEST.search(text := path.read_text(encoding="utf-8"))
            and DATABASE_MARK not in text
        ]

        self.assertEqual(unmarked, [])


if __name__ == "__main__":
    unittest.main()
