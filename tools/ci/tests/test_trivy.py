"""tools/ci/trivy.sh: what it asks of trivy and how it judges the two passes, by a fake trivy."""

from __future__ import annotations

import os
import tempfile
import unittest
from pathlib import Path

from . import support

SCRIPT = "trivy.sh"
IGNORE = ".trivyignore.yaml"


class TrivyTests(unittest.TestCase):
    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        root = Path(self._tmp.name)
        self.repo = root / "repo"
        self.repo.mkdir()
        (self.repo / IGNORE).write_text("# nenhum risco aceito\n", encoding="utf-8")
        self.tools = root / "bin"
        self.tools.mkdir()
        self.record = root / "calls"

    def scan(self, *exits: int) -> tuple[int, list[str], list[list[str]]]:
        """Runs the script with a trivy that exits with ``exits`` in turn and records each call."""
        fake = self.tools / "trivy"
        codes = " ".join(map(str, exits))
        fake.write_text(
            "#!/usr/bin/env bash\n"
            f'record="{self.record.as_posix()}"\n'
            '{ printf "%s\\n" "$@"; echo "--"; } >> "$record"\n'
            f"codes=({codes})\n"
            'calls=$(grep -c "^--$" "$record")\n'
            'exit "${codes[$((calls - 1))]}"\n',
            encoding="utf-8",
            newline="\n",
        )
        fake.chmod(0o755)
        env = {**os.environ, "PATH": f"{self.tools}{os.pathsep}{os.environ['PATH']}"}
        code, lines = support.run(SCRIPT, self.repo, env=env)
        calls: list[list[str]] = []
        if self.record.exists():
            text = self.record.read_text(encoding="utf-8")
            calls = [call.splitlines() for call in text.split("--\n") if call]
        return code, lines, calls

    def test_a_clean_tree_passes_after_both_passes(self) -> None:
        code, lines, calls = self.scan(0, 0)

        self.assertEqual(code, 0, lines)
        self.assertEqual(len(calls), 2)
        self.assertIn("nenhum achado do trivy em aberto", lines)

    def test_the_first_pass_reads_vulnerabilities_at_every_severity(self) -> None:
        _, _, calls = self.scan(0, 0)

        first = calls[0]
        self.assertEqual(first[first.index("--scanners") + 1], "vuln")
        self.assertNotIn("--severity", first)

    def test_the_second_pass_reads_secrets_and_misconfiguration_at_high_and_critical(self) -> None:
        _, _, calls = self.scan(0, 0)

        second = calls[1]
        self.assertEqual(second[second.index("--scanners") + 1], "secret,misconfig")
        self.assertEqual(second[second.index("--severity") + 1], "HIGH,CRITICAL")

    def test_both_passes_read_the_accepted_risks_and_list_them(self) -> None:
        _, _, calls = self.scan(0, 0)

        for call in calls:
            with self.subTest(scanners=call[call.index("--scanners") + 1]):
                self.assertEqual(call[0], "fs")
                self.assertEqual(call[call.index("--ignorefile") + 1], IGNORE)
                self.assertIn("--show-suppressed", call)
                self.assertEqual(call[call.index("--exit-code") + 1], "1")
                self.assertEqual(call[-1], ".")

    def test_nothing_leaves_the_machine_but_the_database_download(self) -> None:
        _, _, calls = self.scan(0, 0)

        for call in calls:
            with self.subTest(scanners=call[call.index("--scanners") + 1]):
                self.assertIn("--disable-telemetry", call)
                self.assertIn("--skip-version-check", call)

    def test_build_output_and_virtual_environments_are_skipped(self) -> None:
        _, _, calls = self.scan(0, 0)

        for call in calls:
            skipped = {call[i + 1] for i, arg in enumerate(call) if arg == "--skip-dirs"}
            self.assertEqual(skipped, {".verify-code", "**/.venv", "**/bin", "**/obj"})

    def test_a_vulnerable_lock_fails_and_the_second_pass_still_runs(self) -> None:
        code, lines, calls = self.scan(1, 0)

        self.assertEqual(code, 1)
        self.assertEqual(len(calls), 2)
        self.assertIn("dependência vulnerável sem risco aceito, ou o trivy falhou (saída 1)", lines)
        self.assertNotIn("nenhum achado do trivy em aberto", lines)

    def test_a_secret_or_misconfiguration_fails(self) -> None:
        code, lines, _ = self.scan(0, 1)

        self.assertEqual(code, 1)
        expected = "segredo ou configuração HIGH/CRITICAL sem risco aceito, ou o trivy falhou"
        self.assertIn(f"{expected} (saída 1)", lines)

    def test_a_trivy_that_breaks_fails_with_its_exit_code(self) -> None:
        code, lines, _ = self.scan(0, 2)

        self.assertEqual(code, 1)
        self.assertTrue(any(line.endswith("(saída 2)") for line in lines), lines)

    def test_a_missing_accepted_risks_file_fails_before_any_scan(self) -> None:
        (self.repo / IGNORE).unlink()

        code, lines, calls = self.scan(0, 0)

        self.assertEqual(code, 1)
        self.assertEqual(calls, [])
        self.assertIn(f"falta {IGNORE}, com os riscos aceitos e o prazo de cada um", lines)


class IgnoreFileTests(unittest.TestCase):
    """The accepted risks of the repository, in the format trivy reads."""

    def test_the_repository_keeps_the_file_at_its_root(self) -> None:
        text = (support.CI.parents[1] / IGNORE).read_text(encoding="utf-8")

        self.assertIn("expired_at", text)
        self.assertIn("statement", text)


if __name__ == "__main__":
    unittest.main()
