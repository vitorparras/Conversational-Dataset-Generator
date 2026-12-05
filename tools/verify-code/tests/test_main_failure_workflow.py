"""Tests for the job that opens an issue labelled bug when a push to main fails."""

from __future__ import annotations

import re
import unittest

from . import support

WORKFLOW = support.VERIFY_CODE.parents[1] / ".github" / "workflows" / "verify-code.yml"
NAME = "main_failure"


def text() -> str:
    return WORKFLOW.read_text(encoding="utf-8")


class MainFailureWorkflowTests(unittest.TestCase):
    def test_it_runs_only_when_a_job_of_a_push_failed(self) -> None:
        self.assertIn(
            "    if: ${{ failure() && github.event_name == 'push' }}\n",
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

    def test_it_opens_one_issue_labelled_bug_that_cites_the_commit_and_the_run(self) -> None:
        job = support.workflow_job(text(), NAME)

        self.assertEqual(1, job.count("gh "))
        self.assertIn("gh issue create --label bug", job)
        self.assertIn("$GITHUB_SHA", job)
        self.assertIn(
            "RUN_URL: ${{ github.server_url }}/${{ github.repository }}"
            "/actions/runs/${{ github.run_id }}",
            job,
        )
        self.assertNotIn("github.event.head_commit", job)
