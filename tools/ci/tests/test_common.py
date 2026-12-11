"""Tests for what the steps share: the process runner, the output tail and the child environment."""

from __future__ import annotations

import os
import signal
import subprocess
import sys
import tempfile
import time
import unittest
from pathlib import Path
from typing import Any
from unittest import mock

from ci.shared import common


def _spawning(pids: Path) -> list[str]:
    """A command that starts a long-lived grandchild and records both pids in ``pids``."""
    script = (
        "import os, pathlib, subprocess, sys, time\n"
        "grandchild = subprocess.Popen([sys.executable, '-c', 'import time; time.sleep(60)'])\n"
        f"pathlib.Path({str(pids)!r}).write_text(f'{{os.getpid()}} {{grandchild.pid}}')\n"
        "time.sleep(60)\n"
    )
    return [sys.executable, "-c", script]


def _kill(pid: int) -> None:
    if os.name != "nt":
        os.kill(pid, signal.SIGKILL)


def _is_alive(pid: int) -> bool:
    """Whether a process with this pid is still running (a zombie counts as gone)."""
    if os.name == "nt":
        listing = subprocess.run(
            ["tasklist", "/FI", f"PID eq {pid}", "/NH"], capture_output=True, text=True, check=False
        )
        return str(pid) in listing.stdout
    try:
        os.kill(pid, 0)
    except ProcessLookupError:
        return False
    stat = Path(f"/proc/{pid}/stat")
    return not (
        stat.exists() and stat.read_text(encoding="utf-8").rsplit(")", 1)[1].split()[0] == "Z"
    )


class CommonTests(unittest.TestCase):
    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        self.root = Path(self._tmp.name)

    def test_missing_executable_is_a_failed_outcome_not_an_exception(self) -> None:
        outcome = common.run_process(["zqx-marker-7731-no-such-tool"], self.root)

        self.assertFalse(outcome.ok)
        self.assertIn("não está no PATH", outcome.text)

    def test_a_command_past_its_limit_is_cut_and_says_so(self) -> None:
        sleeper = [sys.executable, "-c", "import time; time.sleep(30)"]

        outcome = common.run_process(sleeper, self.root, 1.0)

        self.assertFalse(outcome.ok)
        self.assertIn("passou de 1 s e foi interrompido", outcome.text)

    def test_a_command_past_its_limit_keeps_what_it_printed_before_the_cut(self) -> None:
        script = (
            "import sys, time; print('ZQX-MARKER-5120 etapa 1', flush=True); "
            "print('ZQX-MARKER-5120 etapa 2', file=sys.stderr, flush=True); time.sleep(30)"
        )

        outcome = common.run_process([sys.executable, "-c", script], self.root, 2.0)

        self.assertFalse(outcome.ok)
        lines = outcome.text.splitlines()
        self.assertIn("ZQX-MARKER-5120 etapa 1", lines)
        self.assertIn("ZQX-MARKER-5120 etapa 2", lines)
        self.assertEqual(f"'{sys.executable}' passou de 2 s e foi interrompido", lines[-1])
        self.assertTrue(outcome.cut)

    def test_a_command_past_its_limit_leaves_no_child_or_grandchild_alive(self) -> None:
        pids = self.root / "pids.txt"

        started = time.monotonic()
        outcome = common.run_process(_spawning(pids), self.root, 4.0)
        elapsed = time.monotonic() - started

        self.assertFalse(outcome.ok)
        self.assertIn("passou de 4 s e foi interrompido", outcome.text)
        self.assertLess(elapsed, 30, "the run waited for the grandchild instead of cutting it")
        child, grandchild = (int(pid) for pid in pids.read_text(encoding="utf-8").split())
        self.assertFalse(_is_alive(child), "the child outlived the limit")
        self.assertFalse(_is_alive(grandchild), "the grandchild outlived the limit")

    def test_an_interrupt_kills_the_child_and_grandchild_and_propagates(self) -> None:
        pids = self.root / "pids.txt"
        real_communicate: Any = vars(subprocess.Popen)["communicate"]
        interrupted = False

        def communicate(process: subprocess.Popen[str], *args: Any, **kwargs: Any) -> Any:
            nonlocal interrupted
            if interrupted:
                return real_communicate(process, *args, **kwargs)
            interrupted = True
            deadline = time.monotonic() + 20
            while not pids.exists() and time.monotonic() < deadline:
                time.sleep(0.05)
            time.sleep(0.3)
            raise KeyboardInterrupt

        with (
            mock.patch.object(subprocess.Popen, "communicate", communicate),
            self.assertRaises(KeyboardInterrupt),
        ):
            common.run_process(_spawning(pids), self.root)

        child, grandchild = (int(pid) for pid in pids.read_text(encoding="utf-8").split())
        self.assertFalse(_is_alive(child), "the child outlived the interrupt")
        self.assertFalse(_is_alive(grandchild), "the grandchild outlived the interrupt")

    @unittest.skipIf(os.name == "nt", "a new session is POSIX only")
    def test_a_descendant_out_of_the_group_does_not_hold_the_run_forever(self) -> None:
        pids = self.root / "pids.txt"
        script = (
            "import pathlib, subprocess, sys, time\n"
            "escaped = subprocess.Popen([sys.executable, '-c', 'import time; time.sleep(60)'],"
            " start_new_session=True)\n"
            f"pathlib.Path({str(pids)!r}).write_text(str(escaped.pid))\n"
            "time.sleep(60)\n"
        )

        started = time.monotonic()
        outcome = common.run_process([sys.executable, "-c", script], self.root, 2.0)
        elapsed = time.monotonic() - started

        self.addCleanup(_kill, int(pids.read_text(encoding="utf-8")))
        self.assertFalse(outcome.ok)
        self.assertLess(elapsed, 30, "the drain after the cut waited for the escaped process")

    def test_a_command_inside_its_limit_keeps_its_output_and_exit_code(self) -> None:
        script = "import sys; print('out'); print('err', file=sys.stderr); sys.exit(3)"

        outcome = common.run_process([sys.executable, "-c", script], self.root, 30.0)

        self.assertFalse(outcome.ok)
        self.assertFalse(outcome.cut)
        self.assertEqual(outcome.code, 3)
        self.assertIn("out", outcome.text)
        self.assertIn("err", outcome.text)

    def test_output_in_the_console_code_page_is_read_with_its_accents(self) -> None:
        script = "import sys; sys.stderr.buffer.write('não é a execução'.encode('cp850'))"

        with mock.patch("ci.shared.common._console_encoding", return_value="cp850"):
            outcome = common.run_process([sys.executable, "-c", script], self.root)

        self.assertEqual(outcome.text, "não é a execução")

    def test_output_in_utf8_is_read_as_utf8_whatever_the_console_code_page(self) -> None:
        script = "import sys; sys.stdout.buffer.write('não é a execução'.encode('utf-8'))"

        with mock.patch("ci.shared.common._console_encoding", return_value="cp850"):
            outcome = common.run_process([sys.executable, "-c", script], self.root)

        self.assertEqual(outcome.text, "não é a execução")

    def test_a_byte_no_encoding_defines_is_replaced_instead_of_failing_the_run(self) -> None:
        script = "import sys; sys.stdout.buffer.write(bytes([0x61, 0x81, 0x62]))"

        with mock.patch("ci.shared.common._console_encoding", return_value="cp1252"):
            outcome = common.run_process([sys.executable, "-c", script], self.root)

        self.assertEqual(outcome.text, "a�b")

    def test_the_console_fallback_does_not_hide_an_error_that_is_not_of_decoding(self) -> None:
        with self.assertRaises(UnicodeEncodeError):
            "é".encode("ascii", errors=common.CONSOLE_FALLBACK)

    @unittest.skipUnless(os.name == "nt", "only Windows has a console code page")
    def test_without_a_console_the_system_code_page_is_used(self) -> None:
        script = "import sys; sys.stdout.buffer.write('é'.encode('oem'))"

        with mock.patch("ctypes.windll.kernel32.GetConsoleOutputCP", return_value=0):
            outcome = common.run_process([sys.executable, "-c", script], self.root)

        self.assertEqual(outcome.text, "é")

    @unittest.skipUnless(os.name == "nt", "only Windows has a console code page")
    def test_the_code_page_is_the_one_the_child_finds_in_its_console(self) -> None:
        script = (
            "import ctypes, sys; page = ctypes.windll.kernel32.GetConsoleOutputCP(); "
            "sys.stdout.buffer.write('é'.encode(f'cp{page}'))"
        )

        outcome = common.run_process([sys.executable, "-c", script], self.root)

        self.assertEqual(outcome.text, "é")

    def test_a_context_runs_commands_with_a_limit_through_the_process_runner(self) -> None:
        context = common.Context(self.root, self.root, common.run_process)

        self.assertIs(context.run_for, common.run_process)

    def test_finished_command_carries_its_exit_code(self) -> None:
        outcome = common.run_process([sys.executable, "-c", "raise SystemExit(69)"], self.root)

        self.assertFalse(outcome.ok)
        self.assertEqual(outcome.code, 69)

    def test_child_environment_adds_the_telemetry_opt_out(self) -> None:
        environment = common.child_environment({"OTHER": "kept"})

        self.assertEqual(environment, {"OTHER": "kept", "DOTNET_CLI_TELEMETRY_OPTOUT": "1"})

    def test_tail_keeps_only_the_last_lines_indented(self) -> None:
        text = "\n".join(str(n) for n in range(40))

        lines = common.tail(text)

        self.assertEqual(len(lines), common.OUTPUT_TAIL_LINES)
        self.assertEqual(lines[-1], "  | 39")

    def test_reset_directory_discards_earlier_content(self) -> None:
        target = self.root / "out"
        target.mkdir()
        (target / "stale.txt").write_text("old", encoding="utf-8")

        common.reset_directory(target)

        self.assertEqual(list(target.iterdir()), [])
