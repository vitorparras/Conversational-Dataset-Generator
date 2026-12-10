"""Tests for the nightly mutation of main: the schedule runs every day, the matrix keeps the report
of a module that fails, and a failure opens one issue per module, never two while one is open."""

from __future__ import annotations

import json
import tempfile
import unittest
from collections.abc import Sequence
from dataclasses import dataclass, field
from pathlib import Path

import mutation_issue
import yaml

from steps.common import CommandOutcome

from . import support

WORKFLOW = support.VERIFY_CODE.parents[1] / ".github/workflows/verify-code.yml"
RUN = "https://example.invalid/runs/1"
SURVIVOR = "  sobrevivente: core/src/Core.Alpha/Code.cs:12 — troca de + por -"
REPORT = f"FALHOU  mutation       3.0 s\n       Alpha (`Core.Alpha`): 4 gerados\n{SURVIVOR}\n"
TITLE = "Mutação noturna reprovou em `Core.Alpha`"
MILESTONES = "repos/{owner}/{repo}/milestones?per_page=100"
TITLE_UNREPORTED = "Mutação noturna reprovou em `sem relatório`"


def job(name: str) -> str:
    return support.workflow_job(WORKFLOW.read_text(encoding="utf-8"), name)


@dataclass
class FakeGitHub:
    """Answers `gh` with the open issues it holds and records what was asked of it."""

    open_issues: list[dict[str, object]] = field(default_factory=list[dict[str, object]])
    milestones: list[str] = field(default_factory=list[str])
    listing_fails: bool = False
    refuses: str = ""
    calls: list[list[str]] = field(default_factory=list[list[str]])
    bodies: list[str] = field(default_factory=list[str])

    def __call__(self, command: Sequence[str], cwd: Path, seconds: float = 0.0) -> CommandOutcome:
        self.calls.append(list(command))
        if "--body-file" in command:
            self.bodies.append(Path(command[command.index("--body-file") + 1]).read_text("utf-8"))
        if command[1:3] == ["issue", "list"]:
            fields = command[command.index("--json") + 1].split(",")
            shown = [{k: v for k, v in issue.items() if k in fields} for issue in self.open_issues]
            return CommandOutcome(not self.listing_fails, json.dumps(shown))
        if command[1] == "api" and self.refuses == "api":
            return CommandOutcome(False, "HTTP 502")
        if command[1:] == ["api", MILESTONES]:
            return CommandOutcome(True, json.dumps([{"title": name} for name in self.milestones]))
        return CommandOutcome(command[2] != self.refuses, "")

    def asked(self, verb: str) -> list[list[str]]:
        return [call for call in self.calls if call[1:3] == ["issue", verb]]

    def titles(self) -> list[str]:
        return [call[call.index("--title") + 1] for call in self.asked("create")]


class IssueTests(unittest.TestCase):
    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        self.folder = Path(self._tmp.name)
        self.written: list[str] = []

    def failed(self, module: str, report: str = REPORT) -> Path:
        artifact = self.folder / f"relatorio-{module.replace('/', '-').replace('@', '-')}"
        support.write(artifact, "modulo.txt", f"{module}\n")
        support.write(artifact, "relatorio.txt", report)
        self.written.append(module)
        return artifact

    def passed(self, module: str) -> None:
        support.write(self.failed(module, "passou  mutation\n"), mutation_issue.PASSED, "")

    def file(self, github: FakeGitHub, matrix: list[str] | None = None) -> int:
        listed = json.dumps(self.written if matrix is None else matrix)
        return mutation_issue.main([str(self.folder), RUN, listed], run=github)

    def test_a_failure_opens_an_issue_with_the_module_the_run_and_the_survivors(self) -> None:
        self.failed("Core.Alpha")
        github = FakeGitHub()

        code = self.file(github)

        self.assertEqual(code, 0)
        created = github.asked("create")
        self.assertEqual(len(created), 1)
        self.assertEqual(created[0][created[0].index("--title") + 1], TITLE)
        self.assertIn(RUN, github.bodies[0])
        self.assertIn("`Core.Alpha`", github.bodies[0])
        self.assertIn(SURVIVOR.strip(), github.bodies[0])

    def test_a_second_failure_of_the_module_comments_on_the_open_issue(self) -> None:
        self.failed("Core.Alpha")
        github = FakeGitHub(open_issues=[{"number": 7, "title": TITLE}])

        self.file(github)

        self.assertEqual(github.asked("create"), [])
        self.assertEqual([call[3] for call in github.asked("comment")], ["7"])
        self.assertIn(RUN, github.bodies[0])

    def test_an_open_issue_of_another_module_does_not_take_the_failure(self) -> None:
        self.failed("Core.Alpha")
        other = "Mutação noturna reprovou em `Core.Alpha.Inner`"
        github = FakeGitHub(open_issues=[{"number": 7, "title": other}])

        self.file(github)

        self.assertEqual(len(github.asked("create")), 1)
        self.assertEqual(github.asked("comment"), [])

    def test_the_parts_of_one_module_make_one_issue(self) -> None:
        self.failed("Core.Alpha@1/2")
        self.failed("Core.Alpha@2/2")
        github = FakeGitHub()

        self.file(github)

        self.assertEqual(len(github.asked("create")), 1)
        self.assertIn("Core.Alpha@1/2", github.bodies[0])
        self.assertIn("Core.Alpha@2/2", github.bodies[0])

    def test_two_modules_make_two_issues(self) -> None:
        self.failed("Core.Alpha")
        self.failed("Core.Beta", REPORT.replace("Alpha", "Beta"))
        github = FakeGitHub()

        self.file(github)

        titles = [call[call.index("--title") + 1] for call in github.asked("create")]
        self.assertEqual(sorted(titles), [TITLE, TITLE.replace("Alpha", "Beta")])

    def test_a_failure_with_no_survivor_says_where_to_look(self) -> None:
        self.failed("Core.Alpha", "FALHOU  mutation\n       teto de 20 min excedido\n")
        github = FakeGitHub()

        self.file(github)

        self.assertIn("listado; veja a saída abaixo, se houver, e o run", github.bodies[0])
        self.assertIn("teto de 20 min excedido", github.bodies[0])

    def test_a_listing_that_fails_opens_nothing_and_fails(self) -> None:
        self.failed("Core.Alpha")
        github = FakeGitHub(listing_fails=True)

        code = self.file(github)

        self.assertEqual(code, 1)
        self.assertEqual(github.asked("create"), [])

    def test_a_failure_that_left_no_report_files_the_run_and_fails(self) -> None:
        github = FakeGitHub()

        code = self.file(github, ["Core.Alpha", "Core.Beta"])

        self.assertEqual(code, 1)
        created = github.asked("create")
        self.assertEqual(len(created), 1)
        self.assertEqual(created[0][created[0].index("--title") + 1], TITLE_UNREPORTED)
        self.assertIn(RUN, github.bodies[0])

    def test_a_second_failure_with_no_report_comments_on_the_open_issue(self) -> None:
        github = FakeGitHub(open_issues=[{"number": 9, "title": TITLE_UNREPORTED}])

        self.assertEqual(self.file(github), 1)
        self.assertEqual(github.asked("create"), [])
        self.assertEqual([call[3] for call in github.asked("comment")], ["9"])

    def test_a_missing_folder_is_a_failure_with_no_report(self) -> None:
        github = FakeGitHub()

        code = mutation_issue.main([str(self.folder / "ausente"), RUN, "[]"], run=github)

        self.assertEqual(code, 1)
        self.assertEqual(len(github.asked("create")), 1)

    def test_a_listing_of_modules_that_failed_gives_no_matrix_and_files_the_run(self) -> None:
        github = FakeGitHub()

        code = mutation_issue.main([str(self.folder / "ausente"), RUN, ""], run=github)

        self.assertEqual((code, github.titles()), (1, [TITLE_UNREPORTED]))

    def test_a_job_that_passed_files_nothing(self) -> None:
        self.failed("Core.Alpha")
        self.passed("Core.Beta")
        github = FakeGitHub()

        self.file(github)

        self.assertEqual(github.titles(), [TITLE])

    def test_a_job_with_no_report_files_its_module_beside_the_others(self) -> None:
        self.failed("Core.Alpha")
        self.passed("Core.Beta")
        github = FakeGitHub()

        self.file(github, ["Core.Alpha", "Core.Beta", "Core.Gamma@1/2"])

        self.assertEqual(github.titles(), [TITLE, TITLE.replace("Alpha", "Gamma")])
        self.assertIn(f"Core.Gamma@1/2:\n{mutation_issue.MISSING}", github.bodies[1])


class NightlyWorkflowTests(unittest.TestCase):
    def test_the_schedule_runs_every_day(self) -> None:
        triggers = yaml.safe_load(WORKFLOW.read_text(encoding="utf-8"))[True]

        self.assertEqual(triggers["schedule"], [{"cron": "17 4 * * *"}])

    def test_the_matrix_mutates_the_whole_module_without_a_base(self) -> None:
        matrix = job("mutation_module")

        self.assertIn('--step mutation --module "$MODULE" |', matrix)
        self.assertIn("fetch-depth: 0", matrix)
        for name in ("mutation_module", "mutation_modules"):
            with self.subTest(job=name):
                self.assertNotIn("BASE", job(name))
                self.assertNotIn("--base", job(name))

    def test_only_the_schedule_and_the_manual_run_mutate(self) -> None:
        lines = job("mutation_modules").splitlines()
        condition = next(line for line in lines if line.startswith("    if:"))

        self.assertIn(
            "&& (github.event_name == 'schedule' || github.event_name == 'workflow_dispatch') }}",
            condition,
        )

    def test_the_matrix_fails_when_the_step_fails_even_through_the_copy_of_its_report(self) -> None:
        self.assertIn("set -o pipefail", job("mutation_module"))

    def test_the_matrix_keeps_the_report_of_a_failing_module(self) -> None:
        matrix = job("mutation_module")

        self.assertIn("name: relatorio-${{ steps.log.outputs.name }}", matrix)
        self.assertIn('"$MODULE" > "$RUNNER_TEMP/mutacao/modulo.txt"', matrix)

    def test_at_night_every_job_keeps_its_report_and_marks_a_pass_for_two_weeks(self) -> None:
        matrix = job("mutation_module")
        report = matrix[matrix.index("name: relatorio-") :]

        marked = f'touch "$RUNNER_TEMP/mutacao/{mutation_issue.PASSED}"'
        self.assertIn(f'| tee "$RUNNER_TEMP/mutacao/relatorio.txt"\n          {marked}\n', matrix)
        kept = "if: ${{ failure() || github.event_name == 'schedule' }}"
        self.assertEqual(matrix.count(kept), 2)
        self.assertIn("retention-days: 14", report)
        self.assertIn("if-no-files-found: warn", report)

    def test_only_a_failing_schedule_files_the_issue(self) -> None:
        nightly = job("mutation_nightly")

        self.assertIn("needs: [mutation_modules, mutation_module]\n", nightly)
        self.assertIn("github.event_name == 'schedule'", nightly)
        self.assertIn("needs.mutation_module.result == 'failure'", nightly)
        self.assertIn("needs.mutation_module.result == 'cancelled'", nightly)
        self.assertIn("|| needs.mutation_modules.result == 'failure')", nightly)
        self.assertIn("MODULES: ${{ needs.mutation_modules.outputs.modules }}", nightly)
        self.assertIn('"$RUN_URL" "$MODULES"', nightly)
        self.assertIn("issues: write", nightly)
        self.assertIn("pattern: relatorio-*", nightly)
        self.assertIn("continue-on-error: true", nightly)
        self.assertIn("tools/verify-code/mutation_issue.py", nightly)
