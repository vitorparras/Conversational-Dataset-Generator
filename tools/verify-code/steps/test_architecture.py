"""Runs Core.Tests.Architecture by itself, with Cobertura coverage; it fails empty, like test_core.

The project restores and builds fixtures and a copy of the repository many times over; run with
the other test projects, it kept `test_core` past the limit of one command (#961). `test_core`
takes it out of the solution's run with the property `ArchitectureRunsApart`, and this step runs it
alone, in the same job, on the build `build_core` made. Each dotnet process the tests ran is listed
with its wait for a turn and its run, then the totals, whether the step passes or fails.

The build canaries (`Category=BuildCanary`) run MSBuild over fixtures and the build files; this step
leaves them to `test_build_canaries`, which runs them in a CI leg of their own. With a base (a pull
request), that step dispenses them when the diff reaches no file a build reads."""

from __future__ import annotations

import os
import re
from collections.abc import Generator
from contextlib import contextmanager
from dataclasses import replace
from pathlib import Path, PurePosixPath

from steps.changes import changed_paths
from steps.common import Context, StepResult, failed, passed, reset_directory
from steps.test_core import ARCHITECTURE, WITHOUT_REAL_SERVICE, conclude

NAME = "test_architecture"
RESULTS = "architecture"
PROJECT = f"core/tests/{ARCHITECTURE}/{ARCHITECTURE}.csproj"
DOTNET_LOG_VARIABLE = "ARCHITECTURE_DOTNET_LOG"
DOTNET_LOG = "architecture-dotnet.log"
SECONDS = r"([0-9]+(?:\.[0-9]+)?)s"
DOTNET_LINE = re.compile(rf"^\[dotnet\] (.+) wait={SECONDS} run={SECONDS}$")
CANARIES_NAME = "test_build_canaries"
CANARIES_RESULTS = "build-canaries"
CANARY_TRAIT = "Category=BuildCanary"
WITHOUT_CANARIES = ("--filter-not-trait", CANARY_TRAIT)
ONLY_CANARIES = ("--filter-trait", CANARY_TRAIT)
DISPENSED_NOTE = "dispensados.txt"
CANARIES_DISPENSED = "canários de build dispensados: o diff não alcança arquivo que o build lê"
BUILD_FOLDERS = (f"core/tests/{ARCHITECTURE}/", "core/tests/fixtures/code-rules/")
BUILD_SUFFIXES = (".csproj", ".props", ".targets", ".rsp", ".editorconfig", ".globalconfig")
BUILD_NAMES = ("bannedsymbols.txt", "global.json", "nuget.config")


def reaches_the_build(path: str) -> bool:
    """Whether a build reads the file: a build file, or the canaries and their fixtures."""
    name = PurePosixPath(path).name.lower()
    return path.startswith(BUILD_FOLDERS) or name.endswith(BUILD_SUFFIXES) or name in BUILD_NAMES


def canaries_dispensed(ctx: Context) -> bool:
    """Only with a base whose diff reads and reaches no build file; anything else runs them."""
    if ctx.base is None:
        return False
    paths = changed_paths(ctx)
    return not isinstance(paths, str) and not any(reaches_the_build(p) for p in paths)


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
    return run_suite(ctx, NAME, RESULTS, WITHOUT_CANARIES)


def run_canaries(ctx: Context) -> StepResult:
    """Only the build canaries; dispensed, it runs nothing and leaves a note where they would be."""
    if not canaries_dispensed(ctx):
        return run_suite(ctx, CANARIES_NAME, CANARIES_RESULTS, ONLY_CANARIES)
    results = ctx.out_dir / CANARIES_RESULTS
    reset_directory(results)
    (results / DISPENSED_NOTE).write_text(CANARIES_DISPENSED + "\n", encoding="utf-8")
    return passed(CANARIES_NAME, CANARIES_DISPENSED)


def run_suite(ctx: Context, name: str, folder: str, canaries: tuple[str, str]) -> StepResult:
    if not (ctx.root / PROJECT).is_file():
        return failed(name, f"{PROJECT} não existe: não há suíte de arquitetura para rodar")
    results = ctx.out_dir / folder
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
        *canaries,
        "--results-directory",
        str(results),
    ]
    log = results / DOTNET_LOG
    with environment_with(DOTNET_LOG_VARIABLE, str(log)):
        outcome = ctx.run(command, ctx.root)
    result = conclude(results, (ARCHITECTURE,), outcome, name)
    return replace(result, details=(*result.details, *describe_processes(log)))
