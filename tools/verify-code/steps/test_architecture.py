"""Runs Core.Tests.Architecture by itself, with Cobertura coverage; it fails empty, like test_core.

The project restores and builds fixtures and a copy of the repository many times over; run with
the other test projects, it kept `test_core` past the limit of one command (#961). `test_core`
takes it out of the solution's run with the property `ArchitectureRunsApart`, and this step runs it
alone, in the same job, on the build `build_core` made. Each dotnet process the tests ran is listed
with its wait for a turn and its run, then the totals, whether the step passes or fails."""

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
DOTNET_LOG_VARIABLE = "ARCHITECTURE_DOTNET_LOG"
DOTNET_LOG = "architecture-dotnet.log"
SECONDS = r"([0-9]+(?:\.[0-9]+)?)s"
DOTNET_LINE = re.compile(rf"^\[dotnet\] (.+) wait={SECONDS} run={SECONDS}$")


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


def describe_processes(log: Path) -> tuple[str, ...]:
    """Each dotnet process the tests ran, its wait for a turn and its run, the longest, the totals.

    The tests write one `[dotnet] command wait=Ns run=Ns` line per process to the file; a line that
    is not of that form is ignored, and a missing file or one without processes says so."""
    lines = log.read_text(encoding="utf-8").splitlines() if log.is_file() else []
    runs = [
        (m[1], float(m[2]), float(m[3]))
        for m in (DOTNET_LINE.match(line.strip()) for line in lines)
        if m is not None
    ]
    if not runs:
        return (f"dotnet do {ARCHITECTURE}: nenhum processo registrado",)
    longest = max(runs, key=lambda run: run[2])
    return (
        *(f"  {what} espera {wait:.1f}s execução {ran:.1f}s" for what, wait, ran in runs),
        f"dotnet do {ARCHITECTURE}: {len(runs)} processos, "
        f"execução total {sum(ran for _, _, ran in runs):.1f}s, "
        f"espera total {sum(wait for _, wait, _ in runs):.1f}s, "
        f"maior {longest[0]} {longest[2]:.1f}s",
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
    log = results / DOTNET_LOG
    with environment_with(DOTNET_LOG_VARIABLE, str(log)):
        outcome = ctx.run(command, ctx.root)
    result = conclude(results, (ARCHITECTURE,), outcome, NAME)
    return replace(result, details=(*result.details, *describe_processes(log)))
