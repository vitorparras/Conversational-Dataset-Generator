"""Runs the core test suites with Cobertura coverage; a test project that executes nothing fails.

Skipped tests do not fail the step, but each project that skipped some is named with the reasons,
whether the step passes or fails. The tests that start the real language service are left out
(`Category=RealService`) so the step passes without `uv`; `test_real_service` runs them. So is
Core.Tests.Architecture (MSBuild property `ArchitectureRunsApart`), which `test_architecture`
runs by itself, and so are the tests marked `Category=Database`, which `test_core_database` runs."""

from __future__ import annotations

import os
import re
from dataclasses import dataclass, replace
from datetime import datetime
from pathlib import Path
from xml.etree import ElementTree

from steps.build_core import SOLUTION
from steps.common import CommandOutcome, Context, StepResult, failed, passed, reset_directory, tail

NAME = "test_core"
RESULTS = "core"
DATABASE_NAME = "test_core_database"
DATABASE_RESULTS = "core-database"
DATABASE_TRAIT = "Category=Database"
DATABASE_MARK = 'Trait("Category", "Database")'
TEST_ATTRIBUTE = re.compile(r"\[\w*(Fact|Theory)\b")
# a test project the filter left with no test exits 8: that part has nothing of it to run
EMPTY_PROJECT_PASSES = ("--ignore-exit-code", "8")
REAL_SERVICE_TRAIT = "Category=RealService"
WITHOUT_REAL_SERVICE = ("--filter-not-trait", REAL_SERVICE_TRAIT)
# the project file reads it: with it true, `dotnet test` of the solution does not run the project
ARCHITECTURE_APART = "ArchitectureRunsApart"
ARCHITECTURE = "Core.Tests.Architecture"
APART = "test_architecture"
MESSAGE_LINES = 200


@dataclass(frozen=True)
class TestRun:
    """What one TRX report says: the test assembly, how many tests ran, failed or were skipped."""

    project: str
    executed: int
    failed: int
    skipped: int
    skip_reasons: tuple[str, ...]
    failures: tuple[str, ...] = ()
    start: datetime | None = None
    finish: datetime | None = None


def test_projects(solution: Path) -> tuple[str, ...]:
    """The test projects the solution lists, by name; a library that is no test project is out."""
    text = solution.read_text(encoding="utf-8")
    paths = (p.replace("\\", "/") for p in re.findall(r'Path="([^"]+\.csproj)"', text))
    return tuple(
        sorted(
            Path(p).stem
            for p in paths
            if p.startswith("tests/") and is_test_project(solution.parent / p)
        )
    )


def is_test_project(project: Path) -> bool:
    """A test project unless its file says `IsTestProject` is false; a missing file is one."""
    if not project.is_file():
        return True
    return "<IsTestProject>false</IsTestProject>" not in project.read_text(encoding="utf-8")


def read_trx(path: Path) -> TestRun:
    """The counters and the test assembly of a TRX file; namespaced tags are matched by suffix."""
    root = ElementTree.parse(path).getroot()
    counters = next(e for e in root.iter() if e.tag.endswith("}Counters"))
    method = next((e for e in root.iter() if e.tag.endswith("}TestMethod")), None)
    code_base = method.get("codeBase", "") if method is not None else ""
    project = Path(code_base.replace("\\", "/")).stem
    reasons = {
        (e.findtext("*/{*}StdOut") or "").strip()
        for e in root.iter()
        if e.tag.endswith("}UnitTestResult") and e.get("outcome") == "NotExecuted"
    }
    return TestRun(
        project,
        int(counters.get("executed", "0")),
        int(counters.get("failed", "0")),
        int(counters.get("notExecuted", "0")),
        tuple(sorted(reason for reason in reasons if reason)),
        failed_tests(root),
        *window(root),
    )


def window(root: ElementTree.Element) -> tuple[datetime | None, datetime | None]:
    """When the run started and finished, from `Times`; absent or unreadable, neither is known."""
    times = next((e for e in root.iter() if e.tag.endswith("}Times")), None)
    if times is None:
        return (None, None)
    try:
        start = datetime.fromisoformat(times.get("start", ""))
        return (start, datetime.fromisoformat(times.get("finish", "")))
    except ValueError:
        return (None, None)


def failed_tests(root: ElementTree.Element) -> tuple[str, ...]:
    """Each failed test as `name: first line of its message`, then the rest of the message.

    The rest is kept to the last `MESSAGE_LINES` lines: a test that carries the output of a
    command (the cause of its failure) says it at the end, and the TRX is no place the CI shows."""
    found: list[str] = []
    for result in root.iter():
        if not result.tag.endswith("}UnitTestResult") or result.get("outcome") != "Failed":
            continue
        message = (result.findtext("*/{*}ErrorInfo/{*}Message") or "").strip()
        lines = [line.rstrip() for line in message.splitlines()] or ["sem mensagem"]
        rest = [line for line in lines[1:] if line.strip()]
        if len(rest) > MESSAGE_LINES:
            omitted = len(rest) - MESSAGE_LINES
            rest = [f"({omitted} linha(s) anteriores omitidas)", *rest[-MESSAGE_LINES:]]
        found.append("\n".join([f"{result.get('testName', '?')}: {lines[0].strip()}", *rest]))
    return tuple(found)


def describe_failures(runs: tuple[TestRun, ...]) -> tuple[str, ...]:
    """Per failed test: `  project: name: first line`, then its message as `    | line`."""
    described: list[str] = []
    for run in runs:
        for test in run.failures:
            headline, *rest = test.split("\n")
            described.append(f"  {run.project}: {headline}")
            described.extend(f"    | {line}" for line in rest)
    return tuple(described)


def describe_windows(runs: tuple[TestRun, ...]) -> tuple[str, ...]:
    """When each project ran and for how long, then how many processors the machine has."""
    return (
        *(
            f"  janela {run.project}: {(run.finish - run.start).total_seconds():.1f}s "
            f"({run.start:%H:%M:%S} a {run.finish:%H:%M:%S})"
            for run in runs
            if run.start is not None and run.finish is not None
        ),
        f"vCPUs da máquina: {os.cpu_count()}",
    )


def describe_skips(run: TestRun) -> str:
    """One line per project that skipped tests, with the reasons the tests gave."""
    reasons = "; ".join(run.skip_reasons) or "sem motivo declarado"
    return f"{run.project}: {run.skipped} teste(s) saltado(s) ({reasons})"


def judge(
    runs: tuple[TestRun, ...], projects: tuple[str, ...], dotnet: CommandOutcome, name: str = NAME
) -> StepResult:
    """The verdict, then every project that skipped tests and when each ran, pass or fail."""
    result = verdict(runs, projects, dotnet, name)
    skips = tuple(describe_skips(run) for run in runs if run.skipped > 0)
    return replace(result, details=(*result.details, *skips, *describe_windows(runs)))


def verdict(
    runs: tuple[TestRun, ...], projects: tuple[str, ...], dotnet: CommandOutcome, name: str = NAME
) -> StepResult:
    """Every test project ran at least one test, none failed, and `dotnet test` exited clean."""
    executed = {run.project: run.executed for run in runs if run.executed > 0}
    silent = [p for p in projects if p not in executed]
    if silent:
        return failed(
            name,
            *(f"o projeto de teste {p} não executou nenhum teste" for p in silent),
            *tail(dotnet.text),
        )
    failures = sum(run.failed for run in runs)
    if failures > 0:
        named = describe_failures(runs)
        return failed(name, f"{failures} teste(s) falharam em {name}", *named, *tail(dotnet.text))
    if not dotnet.ok:
        return failed(
            name, "`dotnet test` terminou com erro sem teste reprovado", *tail(dotnet.text)
        )
    return passed(name, f"{sum(executed.values())} testes executados em {len(executed)} projetos")


def asked_in(solution: Path, project: str, database: bool) -> bool:
    """Whether the part must run a test of the project: the database part, with a test file marked
    `Category=Database`; the other, with an unmarked one or none to read. The reading is by file, so
    a file mixing marked and unmarked tests counts as marked."""
    sources = (solution.parent / "tests" / project).rglob("*.cs")
    texts = (f.read_text(encoding="utf-8") for f in sources)
    tests = [text for text in texts if TEST_ATTRIBUTE.search(text)]
    marked = [DATABASE_MARK in text for text in tests]
    return any(marked) if database else not tests or not all(marked)


def run_database(ctx: Context) -> StepResult:
    return run(ctx, database=True)


def run(ctx: Context, database: bool = False) -> StepResult:
    name = DATABASE_NAME if database else NAME
    solution = ctx.root / SOLUTION
    if not solution.is_file():
        return failed(name, f"{SOLUTION} não existe: não há suíte para rodar")
    results = ctx.out_dir / (DATABASE_RESULTS if database else RESULTS)
    reset_directory(results)
    command = [
        "dotnet",
        "test",
        SOLUTION,
        "--no-build",
        "--coverage",
        "--coverage-output-format",
        "cobertura",
        "--report-xunit-trx",
        *WITHOUT_REAL_SERVICE,
        "--filter-trait" if database else "--filter-not-trait",
        DATABASE_TRAIT,
        *EMPTY_PROJECT_PASSES,
        f"-p:{ARCHITECTURE_APART}=true",
        "--results-directory",
        str(results),
    ]
    outcome = ctx.run(command, ctx.root)
    if any(read_trx(trx).project == ARCHITECTURE for trx in results.glob("*.trx")):
        return failed(name, f"o {ARCHITECTURE} rodou no {name}: ele roda sozinho no {APART}")
    others = (p for p in test_projects(solution) if p != ARCHITECTURE)
    projects = tuple(p for p in others if asked_in(solution, p, database))
    return conclude(results, projects, outcome, name)


def conclude(
    results: Path, projects: tuple[str, ...], outcome: CommandOutcome, name: str = NAME
) -> StepResult:
    """The verdict from what the run wrote to the results directory."""
    reports = tuple(read_trx(trx) for trx in sorted(results.glob("*.trx")))
    if not reports:
        return failed(
            name,
            "nenhum relatório de teste foi escrito: o passo não passa vazio",
            *tail(outcome.text),
        )
    result = judge(reports, projects, outcome, name)
    if result.ok and not any(results.glob("*.cobertura.xml")):
        return failed(name, "nenhum relatório de cobertura Cobertura foi escrito")
    return result
