"""What every step shares: the context it runs in, the result it returns and the process runner."""

from __future__ import annotations

import codecs
import contextlib
import ctypes
import os
import shutil
import signal
import subprocess
import sys
from collections.abc import Callable, Mapping, Sequence
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any

OUTPUT_DIRECTORY = ".verify-code"
TELEMETRY_OPT_OUT = ("DOTNET_CLI_TELEMETRY_OPTOUT", "1")
COMMAND_TIMEOUT_SECONDS = 1800
OUTPUT_TAIL_LINES = 30
REAP_SECONDS = 5
CONSOLE_FALLBACK = "console-code-page"
SUMMARY = "GITHUB_STEP_SUMMARY"


@dataclass(frozen=True)
class CommandOutcome:
    """What a command printed, whether it exited with zero, when it ran, its exit code, and whether
    its time limit cut it."""

    ok: bool
    text: str
    code: int | None = None
    cut: bool = False


RunCommand = Callable[[Sequence[str], Path], CommandOutcome]
RunFor = Callable[[Sequence[str], Path, float], CommandOutcome]


@dataclass(frozen=True)
class Context:
    """Where a step runs: the repository root, the output directory and how it runs commands;
    ``module`` narrows the mutation step to one critical module."""

    root: Path
    out_dir: Path
    run: RunCommand
    base: str | None = None
    previous: Path | None = None
    run_for: RunFor = field(default_factory=lambda: run_process)
    module: str | None = None


@dataclass(frozen=True)
class StepResult:
    """The outcome of one step: pass or fail, with the lines a reader needs to act on it."""

    name: str
    ok: bool
    details: tuple[str, ...] = ()
    elapsed: float = 0.0


def passed(name: str, *details: str) -> StepResult:
    return StepResult(name, True, details)


def failed(name: str, *details: str) -> StepResult:
    return StepResult(name, False, details)


def summarize(text: str) -> None:
    """Appends ``text`` to the CI job summary, when the job names one."""
    summary = os.environ.get(SUMMARY)
    if summary:
        with Path(summary).open("a", encoding="utf-8", newline="\n") as stream:
            stream.write(text)


def child_environment(parent: Mapping[str, str]) -> dict[str, str]:
    """The parent's environment plus the telemetry opt-out of the .NET tooling."""
    environment = dict(parent)
    environment[TELEMETRY_OPT_OUT[0]] = TELEMETRY_OPT_OUT[1]
    return environment


def run_process(
    command: Sequence[str], cwd: Path, seconds: float = COMMAND_TIMEOUT_SECONDS
) -> CommandOutcome:
    """Runs a command for at most ``seconds``; a missing tool or a timeout is a failed outcome."""
    try:
        process = subprocess.Popen(
            list(command),
            cwd=cwd,
            env=child_environment(os.environ),
            stdout=subprocess.PIPE,
            stderr=subprocess.PIPE,
            text=True,
            encoding="utf-8",
            # shortcut: cp850 bytes that are valid UTF-8 ("ãç" is C6 87) read as UTF-8, fix if seen
            errors=CONSOLE_FALLBACK,
            **_own_group(),
        )
    except FileNotFoundError:
        return CommandOutcome(
            False, f"'{command[0]}' não está no PATH; instale-o para rodar este passo"
        )
    try:
        stdout, stderr = process.communicate(timeout=seconds)
    except subprocess.TimeoutExpired:
        _kill_tree(process)
        printed = ""
        with contextlib.suppress(subprocess.TimeoutExpired):
            stdout, stderr = process.communicate(timeout=REAP_SECONDS)
            printed = (stdout or "") + (stderr or "")
        _close_pipes(process)
        cut = f"'{command[0]}' passou de {seconds:.0f} s e foi interrompido"
        # What it printed before the cut says where it stopped; the cut stays the last line.
        return CommandOutcome(False, f"{printed.rstrip()}\n{cut}".lstrip(), cut=True)
    except BaseException:
        _kill_tree(process)
        _close_pipes(process)
        raise
    return CommandOutcome(process.returncode == 0, stdout + stderr, process.returncode)


def _console_encoding() -> str:
    """What a child writes in when it does not write UTF-8: on Windows, the console's code page."""
    if sys.platform == "win32":
        page = ctypes.windll.kernel32.GetConsoleOutputCP()
        return f"cp{page}" if page else "oem"
    return "utf-8"


def _from_console(error: UnicodeError) -> tuple[str, int]:
    """Decodes the bytes that are not UTF-8 in the console's encoding."""
    if not isinstance(error, UnicodeDecodeError):
        raise error
    return error.object[error.start : error.end].decode(_console_encoding(), "replace"), error.end


codecs.register_error(CONSOLE_FALLBACK, _from_console)


def _own_group() -> dict[str, Any]:
    """Popen options that put the child in a process group of its own, to kill it as a group."""
    if os.name == "nt":
        return {"creationflags": subprocess.CREATE_NEW_PROCESS_GROUP}
    return {"start_new_session": True}


def _kill_tree(process: subprocess.Popen[str]) -> None:
    """Kills the child and everything it started: a grandchild left alive keeps the pipes open."""
    if os.name == "nt":
        subprocess.run(
            ["taskkill", "/F", "/T", "/PID", str(process.pid)],
            capture_output=True,
            check=False,
        )
    else:
        with contextlib.suppress(ProcessLookupError):
            os.killpg(process.pid, signal.SIGKILL)
    process.kill()
    with contextlib.suppress(subprocess.TimeoutExpired):
        process.wait(timeout=REAP_SECONDS)


def _close_pipes(process: subprocess.Popen[str]) -> None:
    for stream in (process.stdout, process.stderr):
        if stream is not None:
            stream.close()


def tail(text: str) -> tuple[str, ...]:
    """The last lines of a command's output, indented for the report."""
    lines = text.strip().splitlines()[-OUTPUT_TAIL_LINES:]
    return tuple(f"  | {line}" for line in lines)


def reset_directory(path: Path) -> None:
    """An empty directory at ``path``: results of an earlier run never count as this run's."""
    if path.exists():
        shutil.rmtree(path)
    path.mkdir(parents=True)
