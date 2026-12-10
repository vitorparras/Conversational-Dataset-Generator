"""Tests for the job that opens an issue labelled bug when a run of main fails."""

from __future__ import annotations

import re
import shutil
import subprocess
import textwrap
import unittest

from . import support

WORKFLOW = support.VERIFY_CODE.parents[1] / ".github" / "workflows" / "verify-code.yml"
NAME = "main_failure"


BASH = shutil.which("bash")
# Stands in for gh: prints each call and answers `issue list` with the open issues of the test.
FAKE_GH = 'gh() { printf "%s|" "$@"; echo; [ "$1 $2" != "issue list" ] || printf "%b" "$OPEN"; }\n'


def text() -> str:
    return WORKFLOW.read_text(encoding="utf-8")


def calls(event: str, open_issues: str = "") -> list[list[str]]:
    """The gh calls the job makes for the event, given the open issues as `number<TAB>title`."""
    assert BASH is not None
    job = support.workflow_job(text(), NAME)
    script = textwrap.dedent(job[job.index("        run: |\n") :].split("\n", 1)[1])
    done = subprocess.run(
        [BASH, "-c", FAKE_GH + script],
        env={
            "GITHUB_EVENT_NAME": event,
            "GITHUB_SHA": "abcdef1234567890",
            "RUN_URL": "https://run",
            "OPEN": open_issues,
            "PATH": "/usr/bin:/bin",
        },
        capture_output=True,
        encoding="utf-8",
        check=True,
    )
    return [
        line.split("|")[:-1]
        for line in done.stdout.splitlines()
        if line.endswith("|") and not line.startswith("issue|list|")
    ]


class MainFailureWorkflowTests(unittest.TestCase):
    def test_it_runs_when_a_run_of_main_failed_but_never_on_a_pull_request(self) -> None:
        self.assertIn(
            "    if: ${{ failure() && github.event_name != 'pull_request'"
            " && github.ref == 'refs/heads/main' }}\n",
            support.workflow_job(text(), NAME),
        )

    def test_it_waits_for_every_other_job_so_any_failure_reaches_it(self) -> None:
        jobs = set(re.findall(r"^  (\w+):\n", text().split("\njobs:\n", 1)[1], re.MULTILINE))
        needs = re.search(
            r"^    needs: \[([^\]]+)\]", support.workflow_job(text(), NAME), re.MULTILINE
        )

        assert needs is not None
        self.assertEqual(jobs - {NAME}, {n.strip() for n in needs[1].split(",")})

    def test_its_token_only_writes_the_issues_of_this_repository(self) -> None:
        job = support.workflow_job(text(), NAME)

        self.assertIn("    permissions:\n      issues: write\n    steps:", job)
        self.assertIn("GH_TOKEN: ${{ github.token }}", job)
        self.assertIn("GH_REPO: ${{ github.repository }}", job)

    def test_the_run_url_comes_from_the_run_and_not_from_the_commit(self) -> None:
        job = support.workflow_job(text(), NAME)

        self.assertIn(
            "RUN_URL: ${{ github.server_url }}/${{ github.repository }}"
            "/actions/runs/${{ github.run_id }}",
            job,
        )
        self.assertNotIn("github.event.head_commit", job)


@unittest.skipIf(BASH is None, "bash is not installed")
class MainFailureScriptTests(unittest.TestCase):
    NIGHTLY = "main vermelho na régua noturna"

    @staticmethod
    def body(event: str) -> str:
        return (
            f"A execução ({event}) do commit abcdef1234567890 no main reprovou a régua: https://run"
        )

    def create(self, title: str, event: str) -> list[str]:
        return ["issue", "create", "--label", "bug", "--title", title, "--body", self.body(event)]

    def test_a_push_opens_one_issue_per_commit(self) -> None:
        self.assertEqual(
            calls("push", f"7\t{self.NIGHTLY}"),
            [self.create("main vermelho no commit abcdef1", "push")],
        )

    def test_the_schedule_and_the_manual_run_open_the_nightly_issue_when_none_is_open(
        self,
    ) -> None:
        for event in ("schedule", "workflow_dispatch"):
            with self.subTest(event=event):
                self.assertEqual(
                    calls(event, f"3\t{self.NIGHTLY} antiga"),
                    [self.create(self.NIGHTLY, event)],
                )

    def test_the_schedule_comments_on_the_nightly_issue_still_open(self) -> None:
        self.assertEqual(
            calls("schedule", f"3\toutra\n9\t{self.NIGHTLY}\n"),
            [["issue", "comment", "9", "--body", self.body("schedule")]],
        )
