"""The job of verify-code.yml that runs the scripts: on pull requests, against their base."""

from __future__ import annotations

import re
import unittest

from . import support

WORKFLOW = support.CI.parents[1] / ".github" / "workflows" / "verify-code.yml"
BASE = "origin/${{ github.base_ref }}"


def job(name: str) -> str:
    text = WORKFLOW.read_text(encoding="utf-8")
    start = text.index(f"\n  {name}:\n") + 1
    following = re.search(r"^  \w+:\n", text[start + 1 :], re.MULTILINE)
    return text[start : start + 1 + following.start()] if following else text[start:]


class CommitsJobTests(unittest.TestCase):
    def test_the_job_runs_only_on_pull_requests(self) -> None:
        self.assertIn("if: github.event_name == 'pull_request'", job("commits"))

    def test_the_job_fetches_the_whole_history_to_reach_the_base(self) -> None:
        self.assertIn("fetch-depth: 0", job("commits"))

    def test_both_scripts_read_the_branch_against_the_base_of_the_pull_request(self) -> None:
        text = job("commits")

        self.assertIn(f"run: bash tools/ci/ai_attribution.sh {BASE}", text)
        self.assertIn(f"run: bash tools/ci/migration_order.sh {BASE}", text)

    def test_the_migrations_are_read_even_when_a_commit_was_refused(self) -> None:
        text = job("commits")
        migration = text[: text.index("migration_order.sh")].rsplit("- name:", 1)[1]

        self.assertIn("if: ${{ !cancelled() }}", migration)

    def test_the_gate_requires_the_job_green(self) -> None:
        gate = job("gate")

        required = gate.split("REQUIRED: >-", 1)[1].split("run:", 1)[0]

        self.assertRegex(gate, r"needs: \[[^\]]*\bcommits\]")
        self.assertIn("commits=${{ needs.commits.result }}", required)


class TrivyJobTests(unittest.TestCase):
    """The scan of the whole tree: trivy, then pip-audit, on the schedule and the manual run."""

    def test_the_job_runs_both_scripts_and_their_exit_code_decides(self) -> None:
        text = job("trivy")

        self.assertRegex(text, r"(?m)^        run: bash tools/ci/trivy\.sh$")
        self.assertRegex(text, r"(?m)^        run: bash tools/ci/pip_audit\.sh$")

    def test_pip_audit_is_installed_and_runs_even_after_a_trivy_finding(self) -> None:
        steps = job("trivy").split("      - ")
        after = steps[next(i for i, s in enumerate(steps) if "tools/ci/trivy.sh" in s) + 1 :]

        self.assertEqual(len(after), 2)
        for step in after:
            with self.subTest(step=step.splitlines()[0]):
                self.assertIn("        if: ${{ !cancelled() }}\n", step)

    def test_the_action_checks_the_package_sum_before_extracting_it(self) -> None:
        action = support.CI.parents[1] / ".github" / "actions" / "install-trivy" / "action.yml"
        text = action.read_text(encoding="utf-8")
        check = (
            'echo "e24b1c51293c1b15e4ba8d45bbc7891ba053f90278ec2698f3562c993e145fe7  $archive"'
            " | sha256sum -c --strict -"
        )

        self.assertIn("uses: ./.github/actions/install-trivy", job("trivy"))
        self.assertRegex(text, rf"(?m)^ +{re.escape(check)}$")
        self.assertLess(text.index("curl"), text.index(check))
        self.assertLess(text.index(check), text.index("tar -xz"))

    def test_the_old_audit_job_is_gone_and_the_gate_never_waited_for_either(self) -> None:
        gate = job("gate")

        self.assertNotIn("\n  dependencies:\n", WORKFLOW.read_text(encoding="utf-8"))
        self.assertNotRegex(gate, r"needs: \[[^\]]*\b(dependencies|trivy)\b")
