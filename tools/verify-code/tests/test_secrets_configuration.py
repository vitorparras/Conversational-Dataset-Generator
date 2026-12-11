"""Tests for the files that configure the secrets step: rules, ignore list and workflow job."""

from __future__ import annotations

import re
import tomllib
import unittest

from . import support

ROOT = support.VERIFY_CODE.parents[1]
WORKFLOW = ROOT / ".github" / "workflows" / "verify-code.yml"
ACTION = ROOT / ".github" / "actions" / "install-gitleaks" / "action.yml"
VERSION = "8.30.1"
# The archive line of gitleaks_8.30.1_checksums.txt, published with the release.
ARCHIVE_SHA256 = "551f6fc83ea457d62a0d98237cbad105af8d557003051f41f3e7ca7b3f2470eb"
REPO_CONFIG = (ROOT / ".gitleaks.toml").read_text(encoding="utf-8")
IGNORE_FILE = ROOT / ".gitleaksignore"
ACCEPTED_FINGERPRINTS = [
    "e23639b4972b0191179533d5001c6935ed501cfd:language-service/tests/conftest.py:generic-api-key:16",
    "0eabb5d22b10d240550f4ae91fa10b4b88f18bab:core/tests/Core.Host.Tests.Browser/Screens/PasswordScreenTests.cs:generic-api-key:108",
]
FINGERPRINT = re.compile(r"^[0-9a-f]{40}:[^:]+:[a-z0-9-]+:[0-9]+$")
ALLOWANCE_KEYS = {"description", "regexes"}
TOP_LEVEL_KEYS = {"title", "extend", "allowlists"}
NEXT_JOB = re.compile(r"\n  [a-z_-]+:\n")


def ignore_entries(text: str) -> list[str]:
    """The lines of a .gitleaksignore that are not comments or blank."""
    return [line for line in text.splitlines() if line.strip() and not line.startswith("#")]


def malformed(entries: list[str]) -> list[str]:
    """The entries that are not `<40 hex commit>:<path>:<rule>:<line>`."""
    return [entry for entry in entries if not FINGERPRINT.match(entry)]


def job_of(text: str, name: str) -> str:
    """The text of one job of the workflow: from its key to the next job."""
    after = text.split(f"\n  {name}:", 1)[1]
    return NEXT_JOB.split(after, maxsplit=1)[0]


class RepositoryConfigurationTests(unittest.TestCase):
    def setUp(self) -> None:
        self.config = tomllib.loads(REPO_CONFIG)

    def test_the_default_rules_stay_on_and_nothing_else_is_extended(self) -> None:
        self.assertEqual(set(self.config["extend"]), {"useDefault"})
        self.assertIs(self.config["extend"]["useDefault"], True)

    def test_the_top_level_has_no_key_that_could_disable_or_override_a_rule(self) -> None:
        self.assertEqual(set(self.config), TOP_LEVEL_KEYS)

    def test_the_only_allowance_is_the_synthetic_marker(self) -> None:
        allowlists = self.config["allowlists"]

        self.assertEqual(len(allowlists), 1)
        self.assertEqual(allowlists[0]["regexes"], ["^ZQX-[A-Za-z0-9-]+$"])

    def test_the_allowance_has_no_scope_option_that_could_widen_or_narrow_it(self) -> None:
        self.assertEqual(set(self.config["allowlists"][0]), ALLOWANCE_KEYS)


class IgnoreFileTests(unittest.TestCase):
    def setUp(self) -> None:
        self.entries = ignore_entries(IGNORE_FILE.read_text(encoding="utf-8"))

    def test_every_entry_is_a_full_fingerprint_with_its_commit(self) -> None:
        self.assertEqual(malformed(self.entries), [])

    def test_the_only_entries_are_the_accepted_ones(self) -> None:
        self.assertEqual(self.entries, ACCEPTED_FINGERPRINTS)


class WorkflowTests(unittest.TestCase):
    def setUp(self) -> None:
        self.text = WORKFLOW.read_text(encoding="utf-8")
        self.job = job_of(self.text, "secrets")

    def test_the_history_is_fetched_whole(self) -> None:
        self.assertIn("fetch-depth: 0", self.job)

    def test_the_job_runs_on_every_event_including_the_weekly_schedule(self) -> None:
        self.assertNotIn("if:", self.job)
        self.assertIn("schedule:\n    - cron:", self.text)

    def test_the_job_installs_gitleaks_before_running_the_script(self) -> None:
        self.assertLess(
            self.job.index("uses: ./.github/actions/install-gitleaks"),
            self.job.index("bash tools/ci/secrets.sh"),
        )

    def test_the_script_runs_against_the_base_of_the_pull_request(self) -> None:
        self.assertIn("format('origin/{0}', github.base_ref)", self.job)

    def test_the_push_scans_only_the_history_of_the_commit_pushed(self) -> None:
        self.assertIn("github.event_name == 'push' && '--head-only'", self.job)

    def test_the_pull_request_is_decided_before_the_push(self) -> None:
        pull_request = self.job.index("github.event_name == 'pull_request'")

        self.assertLess(pull_request, self.job.index("'--head-only'"))


class InstallActionTests(unittest.TestCase):
    def setUp(self) -> None:
        self.text = ACTION.read_text(encoding="utf-8")

    def test_the_action_downloads_the_pinned_linux_archive(self) -> None:
        self.assertIn(f"/download/v{VERSION}/gitleaks_{VERSION}_linux_x64.tar.gz", self.text)

    def test_the_archive_is_checked_against_its_sha256_before_it_is_extracted(self) -> None:
        check = self.text.index(f'echo "{ARCHIVE_SHA256}  $archive" | sha256sum -c --strict -')

        self.assertLess(check, self.text.index("tar -xz"))
        self.assertLess(self.text.index("curl"), check)


class JobOfTests(unittest.TestCase):
    def test_a_job_ends_where_the_next_job_starts(self) -> None:
        text = "jobs:\n  a:\n    x: 1\n  b:\n    y: 2\n  c:\n    z: 3\n"

        self.assertEqual(job_of(text, "b"), "\n    y: 2")

    def test_a_job_name_with_a_hyphen_ends_the_previous_job(self) -> None:
        text = "jobs:\n  a:\n    x: 1\n  b-c:\n    y: 2\n"

        self.assertEqual(job_of(text, "a"), "\n    x: 1")
