"""secrets.sh with the real gitleaks over synthetic repositories, in each history it reads."""

from __future__ import annotations

import os
import shutil
import tempfile
import unittest
from pathlib import Path

from . import support

SCRIPT = "secrets.sh"
CONFIG = ".gitleaks.toml"
REPO_CONFIG = (support.CI.parents[1] / CONFIG).read_text(encoding="utf-8")
PLAIN_CONFIG = "[extend]\nuseDefault = true\n"
# nosemgrep: secret-literal-python a fake token built to prove that gitleaks catches it
TOKEN = "ghp_" + "aB3dE5gH7jK9mN1pQ3sT5vW7yZ9bC1dE3fG5"
TOKEN_LINE = f'token = "{TOKEN}"\n'
EMBEDDED_MARKER_LINE = 'api_key = "' + "AbCd1234EfGh5678" + "-ZQX-MARKER-7731" + '"\n'
MARKER_LINE = 'api_key = "ZQX-MARKER-7731-default"\n'


@unittest.skipIf(support.BASH is None, "bash is needed to run the script as the runner does")
@unittest.skipIf(shutil.which("gitleaks") is None, "gitleaks is installed by install-gitleaks")
class SecretsTests(unittest.TestCase):
    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        self.repo = Path(self._tmp.name)
        support.git(self.repo, "init", "-q", "-b", "main")
        self.commit(CONFIG, REPO_CONFIG)
        support.git(self.repo, "checkout", "-q", "-b", "change")

    def commit(self, name: str, content: str) -> str:
        target = self.repo / name
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_text(content, encoding="utf-8", newline="\n")
        support.git(self.repo, "add", ".")
        support.git(self.repo, "commit", "-q", "-m", name)
        return support.git(self.repo, "rev-parse", "--short=7", "HEAD")

    def check(self, *args: str) -> tuple[int, list[str]]:
        return support.run(SCRIPT, self.repo, *args)

    def test_a_token_in_the_pull_request_fails_naming_rule_file_line_and_commit(self) -> None:
        short = self.commit("src/a.py", "x = 1\n" + TOKEN_LINE)

        code, lines = self.check("main")

        self.assertEqual(code, 1)
        self.assertIn(f"github-pat src/a.py:2 {short}", lines)

    def test_the_secret_value_never_reaches_the_output(self) -> None:
        self.commit("src/a.py", TOKEN_LINE)

        _, lines = self.check("main")

        self.assertNotIn(TOKEN, "\n".join(lines))
        self.assertNotIn(TOKEN[:12], "\n".join(lines))

    def test_the_author_never_reaches_the_output(self) -> None:
        self.commit("src/a.py", TOKEN_LINE)

        _, lines = self.check("main")

        self.assertNotIn("zqx@example.invalid", "\n".join(lines))
        self.assertFalse(any(line.startswith("ZQX-MARKER-7731") for line in lines), lines)

    def test_a_clean_pull_request_passes_naming_what_it_read(self) -> None:
        self.commit("src/a.py", "x = 1\n")

        code, lines = self.check("main")

        self.assertEqual((code, lines), (0, ["nenhum segredo em main..HEAD"]))

    def test_the_synthetic_marker_is_allowed(self) -> None:
        self.commit("src/a.py", MARKER_LINE)

        code, lines = self.check("main")

        self.assertEqual(code, 0, lines)

    def test_a_token_with_a_gitleaks_allow_comment_is_still_found(self) -> None:
        self.commit("src/a.py", TOKEN_LINE.rstrip("\n") + "  # gitleaks:allow\n")

        code, _ = self.check("main")

        self.assertEqual(code, 1)

    def test_a_secret_that_only_contains_the_marker_is_still_found(self) -> None:
        self.commit("src/a.py", EMBEDDED_MARKER_LINE)

        code, _ = self.check("main")

        self.assertEqual(code, 1)

    def test_the_same_marker_fails_without_the_allowance_of_the_repository(self) -> None:
        self.commit(CONFIG, PLAIN_CONFIG)
        self.commit("src/a.py", MARKER_LINE)

        code, _ = self.check("main")

        self.assertEqual(code, 1)

    def test_a_token_brought_into_the_branch_by_a_merge_is_found(self) -> None:
        support.git(self.repo, "checkout", "-q", "-b", "side", "main")
        short = self.commit("src/side.py", TOKEN_LINE)
        support.git(self.repo, "checkout", "-q", "change")
        self.commit("src/a.py", "x = 1\n")
        support.git(self.repo, "merge", "-q", "--no-ff", "--no-edit", "side")

        code, lines = self.check("main")

        self.assertEqual(code, 1)
        self.assertIn(f"github-pat src/side.py:1 {short}", lines)

    def test_a_token_removed_in_a_later_commit_is_still_found_in_the_history(self) -> None:
        self.commit("src/a.py", TOKEN_LINE)
        self.commit("src/a.py", "x = 1\n")

        code, lines = self.check()

        self.assertEqual(code, 1)
        self.assertIn("segredo(s) em o histórico inteiro (regra, arquivo:linha, commit):", lines)

    def test_commits_before_the_base_are_not_read_in_a_pull_request(self) -> None:
        self.commit("src/a.py", TOKEN_LINE)
        support.git(self.repo, "branch", "-f", "main", "HEAD")
        self.commit("src/b.py", "y = 2\n")

        code, lines = self.check("main")

        self.assertEqual(code, 0, lines)

    def old_branch_with_a_token(self) -> None:
        """A branch the main never held, with a token, left in the clone beside the main."""
        support.git(self.repo, "checkout", "-q", "-b", "old", "main")
        self.commit("src/old.py", TOKEN_LINE)
        support.git(self.repo, "checkout", "-q", "main")

    def test_the_history_of_head_leaves_out_a_branch_the_main_does_not_hold(self) -> None:
        self.old_branch_with_a_token()

        code, lines = self.check("--head-only")

        self.assertEqual((code, lines), (0, ["nenhum segredo em o histórico de HEAD"]))

    def test_the_whole_history_still_finds_the_token_of_that_branch(self) -> None:
        self.old_branch_with_a_token()

        code, _ = self.check()

        self.assertEqual(code, 1)

    def test_the_history_of_head_still_finds_a_token_the_main_holds(self) -> None:
        support.git(self.repo, "checkout", "-q", "main")
        self.commit("src/a.py", TOKEN_LINE)

        code, _ = self.check("--head-only")

        self.assertEqual(code, 1)

    def test_a_token_in_the_pull_request_is_found_beside_an_old_branch(self) -> None:
        self.old_branch_with_a_token()
        support.git(self.repo, "checkout", "-q", "change")
        self.commit("src/b.py", TOKEN_LINE)

        code, lines = self.check("main")

        self.assertEqual(code, 1)
        self.assertIn("segredo(s) em main..HEAD (regra, arquivo:linha, commit):", lines)

    def test_a_missing_config_fails_naming_the_file(self) -> None:
        (self.repo / CONFIG).unlink()

        code, lines = self.check("main")

        self.assertEqual(code, 1)
        self.assertIn(CONFIG, lines[0])

    def test_a_base_that_does_not_exist_fails_instead_of_reading_nothing(self) -> None:
        self.commit("src/a.py", TOKEN_LINE)

        code, lines = self.check("no-such-base")

        self.assertEqual(code, 1)
        self.assertEqual(lines, ["a base no-such-base não existe neste clone; nada foi lido"])

    def test_a_run_that_fails_without_a_finding_is_a_tool_error_and_not_a_pass(self) -> None:
        self.commit(CONFIG, "[extend\n")

        code, lines = self.check("main")

        self.assertEqual(code, 1)
        self.assertIn("o gitleaks falhou sem relatório", lines[0])


if __name__ == "__main__":
    unittest.main()


@unittest.skipIf(support.BASH is None, "bash is needed to run the script as the runner does")
class ArgumentsTests(unittest.TestCase):
    """What the script asks of gitleaks, read from a fake one that records its arguments."""

    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        root = Path(self._tmp.name)
        self.repo = root / "repo"
        self.repo.mkdir()
        (self.repo / CONFIG).write_text(PLAIN_CONFIG, encoding="utf-8")
        tools = root / "bin"
        tools.mkdir()
        self.record = root / "arguments"
        fake = tools / "gitleaks"
        fake.write_text(
            f'#!/usr/bin/env bash\nprintf "%s\\n" "$@" > "{self.record.as_posix()}"\n',
            encoding="utf-8",
            newline="\n",
        )
        fake.chmod(0o755)
        env = {**os.environ, "PATH": f"{tools}{os.pathsep}{os.environ['PATH']}"}
        code, lines = support.run(SCRIPT, self.repo, env=env)
        self.assertEqual(code, 0, lines)
        self.arguments = self.record.read_text(encoding="utf-8").splitlines()

    def test_the_secret_is_always_redacted(self) -> None:
        self.assertIn("--redact", self.arguments)

    def test_the_tool_never_runs_verbose(self) -> None:
        self.assertNotIn("-v", self.arguments)
        self.assertNotIn("--verbose", self.arguments)
