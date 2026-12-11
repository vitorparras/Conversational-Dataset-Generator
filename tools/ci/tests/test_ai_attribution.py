"""ai_attribution.sh against a synthetic git repository: the commits the branch adds are read."""

from __future__ import annotations

import tempfile
import unittest
from pathlib import Path

from . import support

SCRIPT = "ai_attribution.sh"
ASSISTANT_TRAILER = "Co-authored-by: Claude <noreply@anthropic.com>"
GENERATED_LINE = "🤖 Generated with [Claude Code](https://claude.com/claude-code)"


@unittest.skipIf(support.BASH is None, "bash is needed to run the script as the runner does")
class AiAttributionTests(unittest.TestCase):
    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        self.repo = support.repository(Path(self._tmp.name))

    def commit(self, message: str) -> str:
        support.git(self.repo, "commit", "-q", "--allow-empty", "-m", message)
        return support.git(self.repo, "rev-parse", "--short", "HEAD")

    def check(self, *args: str) -> tuple[int, list[str]]:
        return support.run(SCRIPT, self.repo, *(args or ("main",)))

    def test_a_co_author_trailer_that_names_an_assistant_fails_naming_the_commit_and_line(
        self,
    ) -> None:
        short = self.commit(f"feat: x\n\n{ASSISTANT_TRAILER}")

        code, lines = self.check()

        self.assertEqual(code, 1)
        self.assertIn(f"{short}: {ASSISTANT_TRAILER}", lines)

    def test_a_generated_with_line_fails_naming_the_commit_and_the_line(self) -> None:
        short = self.commit(f"feat: x\n\n{GENERATED_LINE}")

        code, lines = self.check()

        self.assertEqual(code, 1)
        self.assertIn(f"{short}: {GENERATED_LINE}", lines)

    def test_the_assistant_is_found_by_its_address_when_the_name_is_innocent(self) -> None:
        self.commit("feat: x\n\nCo-authored-by: Helper <noreply@anthropic.com>")

        self.assertEqual(self.check()[0], 1)

    def test_the_trailer_is_read_whatever_the_case_of_its_key(self) -> None:
        self.commit("feat: x\n\nco-authored-by: Copilot <copilot@github.com>")

        self.assertEqual(self.check()[0], 1)

    def test_every_assistant_named_in_a_co_author_trailer_fails(self) -> None:
        assistants = "Claude Anthropic OpenAI ChatGPT Copilot Gemini Codex Cursor Devin Aider"
        for name in assistants.split():
            with self.subTest(name):
                support.git(self.repo, "checkout", "-q", "-B", "change", "main")
                self.commit(f"feat: x\n\nCo-authored-by: {name} <zqx@example.invalid>")

                self.assertEqual(self.check()[0], 1)

    def test_a_trailer_indented_by_a_unicode_space_fails(self) -> None:
        for space in ("\u00a0", "\u2003", "\u3000"):
            with self.subTest(hex(ord(space))):
                support.git(self.repo, "checkout", "-q", "-B", "change", "main")
                self.commit(f"feat: x\n\n{space}{ASSISTANT_TRAILER}")

                self.assertEqual(self.check()[0], 1)

    def commit_verbatim(self, message: str) -> None:
        """Commits the message as is: git keeps every byte and the script reads it whole."""
        path = Path(self._tmp.name) / "message.txt"
        path.write_bytes(message.encode("utf-8"))
        support.git(
            self.repo, "commit", "-q", "--allow-empty", "--cleanup=verbatim", "-F", str(path)
        )

    def test_a_mark_after_any_line_separator_fails(self) -> None:
        separators = ("\r", "\x0b", "\x0c", "\x1c", "\x1d", "\x1e", "\x85", "\u2028", "\u2029")
        for separator in separators:
            for mark in (ASSISTANT_TRAILER, "Generated with an assistant"):
                with self.subTest(separator=hex(ord(separator)), mark=mark):
                    support.git(self.repo, "checkout", "-q", "-B", "change", "main")
                    self.commit_verbatim(f"feat: x\n\nfoo{separator}{mark}\n")

                    self.assertEqual(self.check()[0], 1)

    def test_a_human_co_author_passes(self) -> None:
        self.commit("feat: x\n\nCo-authored-by: ZQX-HUMAN-0001 <zqx-human@example.invalid>")

        self.assertEqual(self.check(), (0, ["1 commits sem atribuição a IA"]))

    def test_the_dependabot_co_author_passes(self) -> None:
        self.commit(
            "build: bump\n\n"
            "Co-authored-by: dependabot[bot] <49699333+dependabot[bot]@users.noreply.github.com>"
        )

        self.assertEqual(self.check()[0], 0)

    def test_a_message_that_only_mentions_generated_code_passes(self) -> None:
        self.commit("chore: o lock gerado com uv\n\nRegenerated with uv lock; generated with care")

        self.assertEqual(self.check()[0], 0)

    def test_a_commit_already_in_the_base_is_not_read(self) -> None:
        support.git(self.repo, "checkout", "-q", "main")
        self.commit(f"old\n\n{ASSISTANT_TRAILER}")
        support.git(self.repo, "checkout", "-q", "change")
        support.git(self.repo, "merge", "-q", "--no-edit", "main")

        self.assertEqual(self.check()[0], 0)

    def test_every_offending_commit_is_named_not_only_the_first(self) -> None:
        first = self.commit(f"a\n\n{ASSISTANT_TRAILER}")
        second = self.commit(f"b\n\n{GENERATED_LINE}")

        code, lines = self.check()

        self.assertEqual(code, 1)
        self.assertIn(f"{first}: {ASSISTANT_TRAILER}", lines)
        self.assertIn(f"{second}: {GENERATED_LINE}", lines)

    def test_without_a_base_the_script_fails_asking_for_it(self) -> None:
        code, lines = support.run(SCRIPT, self.repo)

        self.assertNotEqual(code, 0)
        self.assertIn("<base>", "\n".join(lines))

    def test_a_base_that_does_not_exist_fails_naming_the_range(self) -> None:
        code, lines = self.check("no-such-ref")

        self.assertEqual(code, 1)
        self.assertIn("`git log no-such-ref..HEAD` falhou", lines)
