"""tools/ci/pip_audit.sh: the export it audits and how it judges pip-audit, by fake tools."""

from __future__ import annotations

import os
import tempfile
import unittest
from pathlib import Path

from . import support

SCRIPT = "pip_audit.sh"
EXPORT = (
    "anyio==4.15.1\n"
    "colorama==0.4.6 ; sys_platform == 'win32'\n"
    "zqx-model @ https://example.invalid/zqx_model-1.0-py3-none-any.whl\n"
    "zqx-lib==2.0 ; sys_platform != 'emscripten'\n"
)


class PipAuditTests(unittest.TestCase):
    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        root = Path(self._tmp.name)
        self.repo = root / "repo"
        self.repo.mkdir()
        self.tools = root / "bin"
        self.tools.mkdir()
        self.uv_arguments = root / "uv-arguments"
        self.audit_arguments = root / "audit-arguments"
        self.audited = root / "audited"

    def fake(self, name: str, body: str) -> None:
        path = self.tools / name
        path.write_text(f"#!/usr/bin/env bash\n{body}", encoding="utf-8", newline="\n")
        path.chmod(0o755)

    def audit(
        self, export: str = EXPORT, uv_exit: int = 0, audit_exit: int = 0
    ) -> tuple[int, list[str]]:
        """Runs the script with a uv that writes ``export`` and a pip-audit that records it."""
        exported = self.tools / "export.txt"
        exported.write_text(export, encoding="utf-8", newline="\n")
        self.fake(
            "uv",
            f'printf "%s\\n" "$@" > "{self.uv_arguments.as_posix()}"\n'
            'while [ "$#" -gt 0 ]; do [ "$1" = --output-file ] && out=$2; shift; done\n'
            f'cp "{exported.as_posix()}" "$out"\n'
            f"exit {uv_exit}\n",
        )
        self.fake(
            "pip-audit",
            f'printf "%s\\n" "$@" > "{self.audit_arguments.as_posix()}"\n'
            'while [ "$#" -gt 0 ]; do [ "$1" = --requirement ] && req=$2; shift; done\n'
            f'cp "$req" "{self.audited.as_posix()}"\n'
            f"exit {audit_exit}\n",
        )
        env = {**os.environ, "PATH": f"{self.tools}{os.pathsep}{os.environ['PATH']}"}
        return support.run(SCRIPT, self.repo, env=env)

    def test_a_clean_tree_passes(self) -> None:
        code, lines = self.audit()

        self.assertEqual(code, 0, lines)
        self.assertIn("serviço: árvore completa auditada pelo pip-audit, nada em aberto", lines)

    def test_the_export_is_the_whole_locked_tree_of_the_service(self) -> None:
        self.audit()

        arguments = self.uv_arguments.read_text(encoding="utf-8").splitlines()
        self.assertEqual(arguments[0], "export")
        for flag in ("--locked", "--all-groups", "--all-extras", "--no-emit-project"):
            with self.subTest(flag=flag):
                self.assertIn(flag, arguments)
        self.assertEqual(arguments[arguments.index("--directory") + 1], "language-service")

    def test_markers_are_dropped_and_the_url_requirement_is_left_out(self) -> None:
        self.audit()

        audited = self.audited.read_text(encoding="utf-8").splitlines()
        self.assertEqual(audited, ["anyio==4.15.1", "colorama==0.4.6", "zqx-lib==2.0"])

    def test_pip_audit_resolves_nothing_and_fails_on_what_it_could_not_audit(self) -> None:
        self.audit()

        arguments = self.audit_arguments.read_text(encoding="utf-8").splitlines()
        for flag in ("--disable-pip", "--no-deps", "--strict"):
            with self.subTest(flag=flag):
                self.assertIn(flag, arguments)

    def test_a_vulnerability_fails(self) -> None:
        code, lines = self.audit(audit_exit=1)

        self.assertEqual(code, 1)
        expected = "vulnerabilidade no serviço, ou o pip-audit falhou: corrija a versão no lock"
        self.assertIn(expected, lines)

    def test_a_stale_or_missing_lock_fails_before_the_audit(self) -> None:
        code, lines = self.audit(uv_exit=2)

        self.assertEqual(code, 1)
        self.assertIn("o uv export falhou; não há árvore do serviço a auditar", lines)
        self.assertFalse(self.audited.exists())

    def test_an_export_without_packages_fails_instead_of_auditing_nothing(self) -> None:
        code, lines = self.audit(export="zqx-model @ https://example.invalid/zqx.whl\n")

        self.assertEqual(code, 1)
        self.assertIn("o uv export não deu nenhum pacote; nada foi auditado", lines)
        self.assertFalse(self.audited.exists())


if __name__ == "__main__":
    unittest.main()
