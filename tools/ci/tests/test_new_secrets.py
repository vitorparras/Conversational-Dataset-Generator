"""tools/database/new_secrets.sh run as the operator runs it, behind an openssl of our own."""

from __future__ import annotations

import os
import subprocess
import tempfile
import unittest
from pathlib import Path

from . import support

SCRIPT = support.CI.parent / "database" / "new_secrets.sh"
NAMES = ("postgres_password", "owner_password", "app_password")


@unittest.skipIf(support.BASH is None, "bash is needed to run the script")
class NewSecretsTests(unittest.TestCase):
    def setUp(self) -> None:
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        self.folder = self.root / "segredos"

    def run_with(self, openssl_body: str) -> int:
        tools = self.root / "bin"
        tools.mkdir(exist_ok=True)
        fake = tools / "openssl"
        fake.write_text(f"#!/usr/bin/env sh\n{openssl_body}\n", encoding="utf-8", newline="\n")
        fake.chmod(0o755)
        env = {**os.environ, "PATH": f"{tools}{os.pathsep}{os.environ['PATH']}"}
        assert support.BASH is not None
        done = subprocess.run(
            [support.BASH, str(SCRIPT), str(self.folder)],
            env=env,
            capture_output=True,
            check=False,
        )
        return done.returncode

    def test_a_failing_openssl_fails_the_script_and_leaves_no_password_file(self) -> None:
        code = self.run_with("exit 1")

        self.assertNotEqual(code, 0)
        self.assertEqual([], [name for name in NAMES if (self.folder / name).exists()])

    def test_an_openssl_that_prints_nothing_fails_the_script_and_leaves_no_password_file(
        self,
    ) -> None:
        code = self.run_with("exit 0")

        self.assertNotEqual(code, 0)
        self.assertEqual([], [name for name in NAMES if (self.folder / name).exists()])

    def test_each_password_is_written_without_the_carriage_return_of_a_windows_openssl(
        self,
    ) -> None:
        code = self.run_with(r"printf '0123456789abcdef0123456789abcdef\r\n'")

        self.assertEqual(code, 0)
        self.assertEqual(
            [b"0123456789abcdef0123456789abcdef\n"] * 3,
            [(self.folder / name).read_bytes() for name in NAMES],
        )


if __name__ == "__main__":
    unittest.main()
