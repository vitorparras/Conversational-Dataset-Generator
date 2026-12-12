"""One step of tools/ci as a command of its own: `--base REF`, the step timed, its report.

Each script that runs one step calls `run_alone` from its main; the exit code is 0 only when the
step passed, 1 when it failed or broke, and 2 for a usage error."""

from __future__ import annotations

import argparse
import io
import sys
import time
import traceback
from collections.abc import Callable, Sequence
from dataclasses import replace
from pathlib import Path

from ci.shared.common import OUTPUT_DIRECTORY, Context, StepResult, run_process
from ci.shared.downloads import retrying, retrying_for

ROOT = Path(__file__).resolve().parents[3]


def print_utf8() -> None:
    """Prints UTF-8 whatever the console code page: cp1252 cannot encode every reported change."""
    for stream in (sys.stdout, sys.stderr):
        if isinstance(stream, io.TextIOWrapper):
            stream.reconfigure(encoding="utf-8")


def report(result: StepResult) -> int:
    """The verdict of the step, with one detail per line; returns the exit code."""
    print(f"{'OK   ' if result.ok else 'FALHA'}  {result.name:<12} {result.elapsed:7.1f} s")
    for line in result.details:
        print(f"       {line}")
    if not result.ok:
        print(f"\nFALHOU — 1 de 1 passos reprovaram: {result.name}")
        return 1
    print(f"\nOK — 1 passos, {result.elapsed:.1f} s")
    return 0


def relative(path: str) -> str:
    try:
        return Path(path).resolve().relative_to(ROOT).as_posix()
    except ValueError:
        return path


def defect(error: Exception) -> str:
    """The step that broke, by file and function, and the line that raised; frame 0 is run_alone."""
    frames = traceback.extract_tb(error.__traceback__)
    broke, raised = frames[min(1, len(frames) - 1)], frames[-1]
    return (
        f"{relative(broke.filename)} ({broke.name}), em {relative(raised.filename)}:{raised.lineno}"
    )


def run_alone(
    run: Callable[[Context], StepResult], argv: Sequence[str] | None, purpose: str
) -> int:
    """Runs ``run`` over the repository, with the base of the command line, and reports it."""
    print_utf8()
    parser = argparse.ArgumentParser(description=purpose)
    parser.add_argument("--base", help="ref de comparação (ex.: origin/main)")
    base = parser.parse_args(argv).base
    ctx = Context(
        ROOT, ROOT / OUTPUT_DIRECTORY, retrying(run_process), base, retrying_for(run_process)
    )
    started = time.perf_counter()
    try:
        result = run(ctx)
    except Exception as error:  # last level: a defect must still print a readable line
        print(f"ERRO — defeito do passo {defect(error)}: {type(error).__name__}: {error}")
        return 1
    return report(replace(result, elapsed=time.perf_counter() - started))
