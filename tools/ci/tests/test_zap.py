"""tools/ci/zap.sh: the passive baseline of ZAP over the core, by a fake docker (#1141)."""

from __future__ import annotations

import os
import re
import tempfile
import unittest
from pathlib import Path

from . import support

SCRIPT = "zap.sh"
RULES = Path("tools") / "ci" / "zap-regras.tsv"
VALID = "10020\tIGNORE\t(Missing Anti-clickjacking Header)\tA tela não abre em moldura (#1141)\n"


class ZapTests(unittest.TestCase):
    """A repository with its rules file and a fake docker that exits as told, recording calls."""

    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        root = Path(self._tmp.name)
        self.repo = root / "repo"
        (self.repo / RULES).parent.mkdir(parents=True)
        self.rules("# nenhuma regra rebaixada\n\n")
        self.tools = root / "bin"
        self.tools.mkdir()
        self.record = root / "calls"
        self.out = root / "zap"

    def rules(self, text: str) -> None:
        (self.repo / RULES).write_text(text, encoding="utf-8", newline="\n")

    def scan(
        self, exit_code: int = 0, *, args: tuple[str, ...] | None = None
    ) -> tuple[int, list[str], list[list[str]]]:
        """Runs the script with a docker that exits with ``exit_code``; returns the exit code, the
        output lines and the arguments of each docker call."""
        fake = self.tools / "docker"
        fake.write_text(
            "#!/usr/bin/env bash\n"
            f'{{ printf "%s\\n" "$@"; echo "--"; }} >> "{self.record.as_posix()}"\n'
            f"exit {exit_code}\n",
            encoding="utf-8",
            newline="\n",
        )
        fake.chmod(0o755)
        env = {**os.environ, "PATH": f"{self.tools}{os.pathsep}{os.environ['PATH']}"}
        given = (self.out.as_posix(),) if args is None else args
        code, lines = support.run(SCRIPT, self.repo, *given, env=env)
        calls: list[list[str]] = []
        if self.record.exists():
            text = self.record.read_text(encoding="utf-8")
            calls = [call.splitlines() for call in text.split("--\n") if call]
        return code, lines, calls

    def test_a_scan_without_alerts_passes_after_one_run_of_zap(self) -> None:
        code, lines, calls = self.scan(0)

        self.assertEqual(code, 0, lines)
        self.assertEqual(len(calls), 1)

    def test_zap_runs_from_the_official_image_pinned_by_digest_on_the_host_network(self) -> None:
        _, _, calls = self.scan(0)

        call = calls[0]
        self.assertEqual(call[:2], ["run", "--rm"])
        self.assertEqual(call[call.index("--network") + 1], "host")
        images = [a for a in call if a.startswith("ghcr.io/")]
        self.assertEqual(len(images), 1, call)
        self.assertRegex(images[0], r"^ghcr\.io/zaproxy/zaproxy:[0-9.]+@sha256:[0-9a-f]{64}$")

    def test_only_the_passive_baseline_runs_against_the_core_over_https(self) -> None:
        _, _, calls = self.scan(0)

        call = calls[0]
        self.assertIn("zap-baseline.py", call)
        self.assertNotIn("zap-full-scan.py", call)
        self.assertNotIn("zap-api-scan.py", call)
        self.assertEqual(call[call.index("-t") + 1], "https://127.0.0.1:5000")
        self.assertNotIn("-I", call)

    def test_the_rules_and_the_three_reports_go_through_the_mounted_folder(self) -> None:
        _, _, calls = self.scan(0)

        call = calls[0]
        mount = call[call.index("-v") + 1]
        self.assertTrue(mount.endswith(":/zap/wrk:rw"), mount)
        self.assertEqual(call[call.index("-c") + 1], "regras.tsv")
        self.assertEqual(call[call.index("-r") + 1], "relatorio.html")
        self.assertEqual(call[call.index("-J") + 1], "relatorio.json")
        self.assertEqual(call[call.index("-w") + 1], "relatorio.md")
        copied = (self.out / "regras.tsv").read_text(encoding="utf-8")
        self.assertEqual(copied, (self.repo / RULES).read_text(encoding="utf-8"))

    def test_an_alert_or_a_failed_scan_fails(self) -> None:
        for exit_code in (1, 2, 3):
            with self.subTest(zap=exit_code):
                self.record.unlink(missing_ok=True)

                code, lines, calls = self.scan(exit_code)

                self.assertEqual(code, 1, lines)
                self.assertEqual(len(calls), 1)
                self.assertTrue(any(f"saída {exit_code}" in line for line in lines), lines)

    def test_a_rule_lowered_with_a_reason_that_cites_an_issue_or_a_decision_is_listed(self) -> None:
        second = "10038\tINFO\t(Content Security Policy Header Not Set)\tVer decisão 0068\n"
        self.rules("# exceções\n" + VALID + second)

        code, lines, calls = self.scan(0)

        self.assertEqual(code, 0, lines)
        self.assertEqual(len(calls), 1)
        self.assertIn("exceções em tools/ci/zap-regras.tsv: 2", lines)
        self.assertTrue(any("10020" in line and "#1141" in line for line in lines), lines)
        self.assertTrue(any("10038" in line and "decisão 0068" in line for line in lines), lines)

    def test_a_rule_out_of_the_closed_form_fails_before_zap_runs(self) -> None:
        bad = {
            "nível WARN": "10020\tWARN\t(Nome)\tmotivo #1141\n",
            "nível FAIL": "10020\tFAIL\t(Nome)\tmotivo #1141\n",
            "fora do escopo": "10020\tOUTOFSCOPE\t.*\tmotivo #1141\n",
            "sem motivo": "10020\tIGNORE\t(Nome)\t\n",
            "motivo sem issue nem decisão": "10020\tIGNORE\t(Nome)\tnão se aplica\n",
            "três campos": "10020\tIGNORE\tmotivo #1141\n",
            "id não numérico": "abc\tIGNORE\t(Nome)\tmotivo #1141\n",
            "comentário recuado": "  # comentário\n",
            "id repetido": VALID + VALID,
            "issue sem número": "10020\tIGNORE\t(Nome)\tver a issue #\n",
            "decisão sem número": "10020\tIGNORE\t(Nome)\tver a decisão 12\n",
            "cinco campos": "10020\tIGNORE\t(Nome)\tmotivo #1141\textra\n",
            "nome sem parênteses": "10020\tIGNORE\tNome\tmotivo #1141\n",
            "fora do escopo com nome": "10020\tOUTOFSCOPE\t(Nome)\tmotivo #1141\n",
        }
        for case, text in bad.items():
            with self.subTest(case=case):
                self.record.unlink(missing_ok=True)
                self.rules(text)

                code, lines, calls = self.scan(0)

                self.assertEqual(code, 1, lines)
                self.assertEqual(calls, [])

    def test_a_missing_rules_file_fails_before_zap_runs(self) -> None:
        (self.repo / RULES).unlink()

        code, lines, calls = self.scan(0)

        self.assertEqual(code, 1, lines)
        self.assertEqual(calls, [])

    def test_the_script_asks_for_the_folder_of_the_reports(self) -> None:
        code, lines, calls = self.scan(0, args=())

        self.assertEqual(code, 1, lines)
        self.assertEqual(calls, [])


class RulesFileTests(unittest.TestCase):
    def test_the_rules_of_the_repository_are_in_the_closed_form(self) -> None:
        text = (support.CI / "zap-regras.tsv").read_text(encoding="utf-8")
        lines = [line for line in text.splitlines() if line.strip() and not line.startswith("#")]

        for line in lines:
            with self.subTest(line=line):
                self.assertRegex(
                    line, r"^[0-9]+\t(IGNORE|INFO)\t\(.+\)\t.*(#[0-9]+|decisão [0-9]{4})"
                )
        self.assertFalse(re.search(r"\r", text))
