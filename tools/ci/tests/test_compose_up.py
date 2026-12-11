"""tools/ci/compose_up.sh: when it brings the installation down, by a fake docker and curl."""

from __future__ import annotations

import os
import re
import tempfile
import unittest
from pathlib import Path

from . import support


class ComposeUpTests(unittest.TestCase):
    """A docker that records each call and a curl that answers the core as ready."""

    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        root = Path(self._tmp.name)
        self.tools = root / "bin"
        self.tools.mkdir()
        self.record = root / "calls"
        for name, body in {
            "docker": f'echo "$*" >> "{self.record.as_posix()}"',
            "curl": """echo '{"ready":true}'""",
        }.items():
            fake = self.tools / name
            fake.write_text(f"#!/usr/bin/env bash\n{body}\n", encoding="utf-8", newline="\n")
            fake.chmod(0o755)

    def up(self, *args: str) -> tuple[int, list[str], list[str]]:
        path = f"{self.tools}{os.pathsep}{os.environ['PATH']}"
        # Git Bash would rewrite the -subj of openssl as a Windows path; Linux ignores it.
        env = {**os.environ, "PATH": path, "MSYS_NO_PATHCONV": "1"}
        code, lines = support.run("compose_up.sh", Path(self._tmp.name), *args, env=env)
        calls = self.record.read_text(encoding="utf-8").splitlines() if self.record.exists() else []
        return code, lines, calls

    def test_without_an_argument_the_installation_goes_down_at_the_end(self) -> None:
        code, lines, calls = self.up()

        self.assertEqual(code, 0, lines)
        self.assertTrue(any(" up --detach --wait --build" in call for call in calls), calls)
        self.assertTrue(calls[-1].endswith("down --volumes --remove-orphans"), calls)

    def test_with_keep_the_installation_stays_up_for_the_steps_after_it(self) -> None:
        code, lines, calls = self.up("--keep")

        self.assertEqual(code, 0, lines)
        self.assertTrue(any(" up --detach --wait --build" in call for call in calls), calls)
        self.assertFalse(any(" down" in call for call in calls), calls)

    def test_an_unknown_argument_fails_before_docker(self) -> None:
        code, lines, calls = self.up("--manter")

        self.assertEqual(code, 1, lines)
        self.assertEqual(calls, [])

    def test_zap_scans_the_address_where_the_core_answered_ready(self) -> None:
        ready = re.search(
            r"(https://127\.0\.0\.1:\d+)/status", (support.CI / "compose_up.sh").read_text()
        )
        zap = (support.CI / "zap.sh").read_text(encoding="utf-8")

        assert ready is not None
        self.assertIn(f"zap-baseline.py -t {ready.group(1)} ", zap)
