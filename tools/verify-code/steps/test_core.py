"""Reads the TRX reports a test run wrote and judges them; a project that ran no test fails.

Skipped tests do not fail the run, but each project that skipped some is named with the reasons,
whether it passes or fails. The canaries step (`test_architecture.run_canaries`) is the one that
runs `dotnet test` and asks for this verdict."""

from __future__ import annotations

import os
from dataclasses import dataclass, replace
from datetime import datetime
from pathlib import Path
from xml.etree import ElementTree

from steps.common import CommandOutcome, StepResult, failed, passed, tail

REAL_SERVICE_TRAIT = "Category=RealService"
WITHOUT_REAL_SERVICE = ("--filter-not-trait", REAL_SERVICE_TRAIT)
ARCHITECTURE = "Core.Tests.Architecture"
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
    runs: tuple[TestRun, ...], projects: tuple[str, ...], dotnet: CommandOutcome, name: str
) -> StepResult:
    """The verdict, then every project that skipped tests and when each ran, pass or fail."""
    result = verdict(runs, projects, dotnet, name)
    skips = tuple(describe_skips(run) for run in runs if run.skipped > 0)
    return replace(result, details=(*result.details, *skips, *describe_windows(runs)))


def verdict(
    runs: tuple[TestRun, ...], projects: tuple[str, ...], dotnet: CommandOutcome, name: str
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


def conclude(
    results: Path, projects: tuple[str, ...], outcome: CommandOutcome, name: str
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
