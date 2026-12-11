"""Tests for the reason a `# noqa` of a ruff security rule must carry in the language service."""

from __future__ import annotations

import os
import re
import subprocess
import sys
import tempfile
import tomllib
import unittest
from pathlib import Path

from .. import noqa_reason
from .support import CI

ROOT = CI.parents[1]
SERVICE = "language-service"
SOURCE = "language-service/tests/unit/test_zqx.py"
CALL = "subprocess.run(command)"


GLOBAL_IGNORES = {"ignore", "extend-ignore", "extend-per-file-ignores"}
SECURITY_PREFIX = re.compile(r"^S\d*$")


def security_ignores(ignores: dict[str, list[str]]) -> dict[str, list[str]]:
    """The per-file ignores that name a ruff security code or prefix (S, S6, S603...)."""
    return {
        glob: codes for glob, codes in ignores.items() if any(map(SECURITY_PREFIX.match, codes))
    }


class NoqaReasonTests(unittest.TestCase):
    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        self.root = Path(self._tmp.name)

    def lint_with(self, line: str, source: str = SOURCE) -> list[str]:
        path = self.root / source
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(f"x = 1\n{line}\n", encoding="utf-8")
        return noqa_reason.unexplained(self.root, SERVICE)

    def run_script(self) -> subprocess.CompletedProcess[str]:
        return subprocess.run(  # the script as the workflow runs it, from the root
            [sys.executable, str(CI / "noqa_reason.py"), SERVICE],
            cwd=self.root,
            capture_output=True,
            text=True,
            encoding="utf-8",
            env={**os.environ, "PYTHONUTF8": "1"},  # the CI's encoding on any machine
            check=False,
        )

    def test_a_security_noqa_without_reason_fails_naming_file_and_line(self) -> None:
        found = self.lint_with(f"{CALL}  # noqa: S603")

        self.assertEqual(
            found, [f"{SOURCE}:2: `# noqa` de regra S sem motivo em pelo menos três palavras"]
        )

    def test_a_reason_of_two_words_is_not_enough(self) -> None:
        found = self.lint_with(f"{CALL}  # noqa: S603 fixed command")

        self.assertTrue(found)

    def test_a_security_code_among_others_still_needs_a_reason(self) -> None:
        found = self.lint_with(f"{CALL}  # noqa: E501, S603")

        self.assertTrue(found)

    def test_a_security_noqa_with_a_reason_lets_the_linters_run(self) -> None:
        found = self.lint_with(f"{CALL}  # noqa: S603 starts the service from a fixed command")

        self.assertEqual(found, [])

    def test_an_uppercase_noqa_still_needs_a_reason(self) -> None:
        found = self.lint_with(f"{CALL}  # NOQA: S603")

        self.assertTrue(found)

    def test_a_file_wide_noqa_fails_even_naming_the_rule(self) -> None:
        found = self.lint_with("# ruff: noqa: S603 the whole file starts fixed commands")

        self.assertIn(f"{SOURCE}:2: `ruff: noqa` cala o arquivo inteiro", found)

    def test_a_noqa_of_other_rules_needs_no_reason(self) -> None:
        found = self.lint_with(f"{CALL}  # noqa: SIM115, E501")

        self.assertEqual(found, [])

    def test_the_sources_of_the_service_are_checked_too(self) -> None:
        found = self.lint_with(f"{CALL}  # noqa: S603", "language-service/src/zqx/run.py")

        self.assertTrue(found)

    def test_the_tools_of_the_service_are_checked_too(self) -> None:
        found = self.lint_with(f"{CALL}  # noqa: S603", "language-service/tools/zqx.py")

        self.assertIn("language-service/tools/zqx.py:2:", found[0])

    def test_the_virtual_environment_is_not_checked(self) -> None:
        found = self.lint_with(f"{CALL}  # noqa: S603", f"{SERVICE}/.venv/lib/zqx.py")

        self.assertEqual(found, [])

    def test_the_script_fails_naming_each_line_and_the_remedy(self) -> None:
        self.lint_with(f"{CALL}  # noqa: S603")

        done = self.run_script()

        self.assertEqual(done.returncode, 1)
        self.assertIn(f"{SOURCE}:2: `# noqa` de regra S sem motivo", done.stdout)
        self.assertIn("escreva `# noqa: Sxxx <por que não é defeito>`", done.stdout)

    def test_the_script_passes_when_every_security_noqa_says_why(self) -> None:
        self.lint_with(f"{CALL}  # noqa: S603 starts the service from a fixed command")

        done = self.run_script()

        self.assertEqual(done.returncode, 0, done.stdout)
        self.assertIn(f"todo `# noqa` de regra S em {SERVICE}/ diz por quê", done.stdout)

    def test_the_service_of_the_repository_explains_every_security_noqa(self) -> None:
        self.assertEqual(noqa_reason.unexplained(ROOT, SERVICE), [])


class RuffConfigurationTests(unittest.TestCase):
    def setUp(self) -> None:
        self.text = (ROOT / "ruff.toml").read_text(encoding="utf-8")

    def test_the_security_rules_and_named_noqa_are_selected(self) -> None:
        self.assertRegex(self.text, r'select = \[.*"S", "PGH004"\]')

    def test_only_the_tools_skip_the_security_rules(self) -> None:
        self.assertIn('"tools/**" = ["S"]', self.text)
        self.assertEqual(self.text.count('= ["S"]'), 1)

    def test_the_service_tests_skip_only_the_assert_rule(self) -> None:
        self.assertIn('"language-service/tests/**" = ["S101"]', self.text)

    def test_no_per_file_ignore_but_the_two_declared_touches_a_security_rule(self) -> None:
        lint = tomllib.loads(self.text)["lint"]

        self.assertEqual(
            security_ignores(lint["per-file-ignores"]),
            {"tools/**": ["S"], "language-service/tests/**": ["S101"]},
        )

    def test_no_global_ignore_can_turn_a_security_rule_off(self) -> None:
        lint = tomllib.loads(self.text)["lint"]

        self.assertEqual(GLOBAL_IGNORES & lint.keys(), set())

    def test_a_function_of_six_parameters_passes_the_lint(self) -> None:
        # Six: ruff's own default lets five through, so only the ignore lets six through.
        source = "def six(a, b, c, d, e, f):\n    return a + b + c + d + e + f\n"
        ruff = [sys.executable, "-m", "ruff", "check", "--config", "ruff.toml"]

        for place in ("tools/zqx.py", "language-service/src/language_service/zqx.py"):
            linted = subprocess.run(  # the real ruff over the repository's configuration
                [*ruff, "--stdin-filename", place, "-"],
                input=source,
                capture_output=True,
                text=True,
                cwd=ROOT,
                check=False,
            )

            self.assertEqual(linted.returncode, 0, linted.stdout + linted.stderr)


if __name__ == "__main__":
    unittest.main()
