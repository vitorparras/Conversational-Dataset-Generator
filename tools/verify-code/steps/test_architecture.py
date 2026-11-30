"""Runs Core.Tests.Architecture by itself, with Cobertura coverage; it fails empty, like test_core.

The project restores and builds fixtures and a copy of the repository many times over; run with
the other test projects, it kept `test_core` past the limit of one command (#961). `test_core`
takes it out of the solution's run with the property `ARCHITECTURE_APART`, and this step runs it
alone, in the same job, on the build `build_core` made. Each msbuild the tests ran is listed, with
the longest and the total, whether the step passes or fails."""

from __future__ import annotations

import os
import re
from collections.abc import Generator
from contextlib import contextmanager
from dataclasses import replace
from pathlib import Path

from steps.common import Context, StepResult, failed, reset_directory
from steps.test_core import ARCHITECTURE, WITHOUT_REAL_SERVICE, conclude

NAME = "test_architecture"
RESULTS = "architecture"
PROJECT = f"core/tests/{ARCHITECTURE}/{ARCHITECTURE}.csproj"
MSBUILD_LOG_VARIABLE = "ARCHITECTURE_MSBUILD_LOG"
MSBUILD_LOG = "architecture-msbuild.log"
MSBUILD_LINE = re.compile(r"^\[msbuild\] (\S+) (\S+) ([0-9]+(?:\.[0-9]+)?)s$")


@contextmanager
def environment_with(name: str, value: str) -> Generator[None]:
    """The process environment with ``name`` set for the commands run inside, put back as it was."""
    previous = os.environ.get(name)
    os.environ[name] = value
    try:
        yield
    finally:
        if previous is None:
            os.environ.pop(name, None)
        else:
            os.environ[name] = previous


def describe_msbuilds(log: Path) -> tuple[str, ...]:
    """Each msbuild the architecture tests ran (`project target seconds`), the longest, the total.

    The tests write one `[msbuild] project target seconds` line per run to the file; a line that is
    not of that form is ignored, and a missing file or one without runs says so in one line."""
    lines = log.read_text(encoding="utf-8").splitlines() if log.is_file() else []
    runs = [
        (m[1], m[2], float(m[3]))
        for m in (MSBUILD_LINE.match(line.strip()) for line in lines)
        if m is not None
    ]
    if not runs:
        return (f"msbuild do {ARCHITECTURE}: nenhuma execução registrada",)
    longest = max(runs, key=lambda run: run[2])
    total = sum(seconds for _, _, seconds in runs)
    return (
        *(f"  msbuild {project} {target} {seconds:.1f}s" for project, target, seconds in runs),
        f"msbuild do {ARCHITECTURE}: {len(runs)} execuções, total {total:.1f}s, "
        f"maior {longest[0]} {longest[1]} {longest[2]:.1f}s",
    )


def run(ctx: Context) -> StepResult:
    if not (ctx.root / PROJECT).is_file():
        return failed(NAME, f"{PROJECT} não existe: não há suíte de arquitetura para rodar")
    results = ctx.out_dir / RESULTS
    reset_directory(results)
    command = [
        "dotnet",
        "test",
        "--project",
        PROJECT,
        "--no-build",
        "--coverage",
        "--coverage-output-format",
        "cobertura",
        "--report-xunit-trx",
        *WITHOUT_REAL_SERVICE,
        "--results-directory",
        str(results),
    ]
    log = results / MSBUILD_LOG
    with environment_with(MSBUILD_LOG_VARIABLE, str(log)):
        outcome = ctx.run(command, ctx.root)
    result = conclude(results, (ARCHITECTURE,), outcome, NAME)
    return replace(result, details=(*result.details, *describe_msbuilds(log)))
