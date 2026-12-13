#!/usr/bin/env python3
"""The pull request gate on this machine, before the push: `python tools/dev/check.py [--base ref]`.

First the build, the tests and the format of the core, over the projects the diff reaches, one at
a time, under the machine lock; then the tools/ci shell scripts the jobs of the `gate` job of
verify-code.yml run, in its order, the docs, as the other workflow, the ruff of the tools, as the
`tools` job runs it, and the commit titles.
Scripts and jobs that need what only the CI sets up are named, not run. No remote build before
the push: this check, then the pull request CI.
The report fits 40 lines (the rest in `.verify-code/check.log`); exit 0 if all pass."""

from __future__ import annotations

import argparse
import re
import shutil
import sys
import time
from collections.abc import Callable, Sequence
from functools import partial

import bootstrap
import commit_titles
import dotnet_steps
import machine_lock
import scope
from ci.shared.common import (
    OUTPUT_DIRECTORY,
    Context,
    StepResult,
    failed,
    passed,
    run_process,
    tail,
)

ROOT = bootstrap.ROOT
LOG = f"{OUTPUT_DIRECTORY}/check.log"
WORKFLOW = ".github/workflows/verify-code.yml"
REPORT_LINES = 40
SCOPED = {
    dotnet_steps.BUILD: dotnet_steps.build,
    dotnet_steps.TESTS: dotnet_steps.tests,
    dotnet_steps.FORMAT: dotnet_steps.format_check,
}
SERVICE = "pede o ambiente do serviço de linguagem"
MSBUILD = "roda o msbuild várias vezes"
PINNED = "pede as ferramentas que a CI instala nas versões fixadas"
TOOLS_SUITE = "a suíte inteira das ferramentas; rode só os módulos tocados"
CI_JOBS = {
    "browser": "o navegador só roda na CI",
    "static_analysis": PINNED,
    "core_tests": f"as pernas com banco e de arquitetura: precisam do banco ou {MSBUILD}",
    "tools": f"os testes com o serviço real e o pyright das ferramentas: {SERVICE}",
    "python": f"testes, noqa, ruff e pyright do serviço: {SERVICE}",
    "properties": f"as propriedades: {SERVICE}",
}
CI_SCRIPT = re.compile(r"\bbash (tools/ci/[\w./-]+\.sh)\b")
# options may come before the path: `python -u tools/ci/x.py` is a step of the gate as well
STEP_SCRIPT = re.compile(r"\bpython3?\b[^\n]*?\s(tools/ci/\w+\.py)\b")
# the core tests and their reports, which need the CI
CI_ONLY_SCRIPTS = ("tools/ci/core_tests_by_trait.sh", "tools/ci/core_test_reports.sh")
IN_CI = {"tools/ci/tools_tests.py": TOOLS_SUITE}
# the python steps of the gate this check neither runs nor names: the classifier and the retry run
# around steps it covers, static_analysis is named by its job, and the rest read the CI reports
UNNAMED = frozenset(
    f"tools/ci/{name}.py"
    for name in ("changes", "retry", "static_analysis", "floors", "tests_ran", "noqa_reason")
)


def docs(ctx: Context) -> StepResult:
    outcome = ctx.run([sys.executable, "tools/verify-docs/verify.py"], ctx.root)
    if outcome.ok:
        return passed("docs", "documentação conforme")
    return failed("docs", "verify-docs reprovou:", *tail(outcome.text))


def ruff_tools(ctx: Context) -> StepResult:
    """The format and the check of the ruff over tools/, as the `tools` job runs them; both run."""
    ruff = [sys.executable, "-m", "ruff"]
    config = ["--config", "ruff.toml", "tools"]
    outcomes = [
        ctx.run([*ruff, *step, *config], ctx.root) for step in (["format", "--check"], ["check"])
    ]
    if all(outcome.ok for outcome in outcomes):
        return passed("ruff_tools", "ferramentas no formato e sem achado do ruff")
    found = [line for outcome in outcomes if not outcome.ok for line in tail(outcome.text)]
    return failed("ruff_tools", "o ruff reprovou tools/:", *found)


def timed(step: Callable[..., StepResult], ctx: Context, *args: object) -> StepResult:
    start = time.monotonic()
    result = step(ctx, *args)
    return StepResult(result.name, result.ok, result.details, time.monotonic() - start)


def gate_text() -> str:
    return (ROOT / WORKFLOW).read_text(encoding="utf-8")


def job_text(text: str, name: str) -> str:
    """One job under `jobs:`, from its key up to the next job; a missing job is an error."""
    jobs = text[match.end() :] if (match := re.search(r"^jobs:\n", text, re.MULTILINE)) else ""
    found = re.search(rf"^  {re.escape(name)}:\n", jobs, re.MULTILINE)
    if not found:
        raise ValueError(f"o workflow não tem o job `{name}` em `jobs:`")
    following = re.search(r"^  [\w-]+:\n", jobs[found.end() :], re.MULTILINE)
    return jobs[found.start() : found.end() + following.start() if following else None]


def gate_jobs(text: str) -> list[str]:
    """The jobs the `gate` job needs; a `needs` it cannot read on one line is an error."""
    needs = re.search(r"^    needs: \[([^\]]*)\]$", job_text(text, "gate"), re.MULTILINE)
    if not needs:
        raise ValueError("o job `gate` não tem `needs: [...]` numa linha só")
    return [job.strip() for job in needs.group(1).split(",") if job.strip()]


def gate_texts(text: str) -> list[str]:
    """The text of each job the gate needs, in the order of its `needs`."""
    return [job_text(text, job) for job in gate_jobs(text)]


def ci_scripts(text: str) -> list[str]:
    """The tools/ci scripts the jobs of the gate run, in the order of its `needs` and of the job."""
    found = (path for job in gate_texts(text) for path in CI_SCRIPT.findall(job))
    return [path for path in found if path not in CI_ONLY_SCRIPTS]


def left_to_ci(text: str) -> dict[str, list[str]]:
    """The tools/ci steps of the gate this check leaves to the CI, by reason, named by file."""
    left: dict[str, list[str]] = {}
    for path in (path for job in gate_texts(text) for path in STEP_SCRIPT.findall(job)):
        if why := IN_CI.get(path):
            left.setdefault(why, []).append(path.rsplit("/", 1)[-1].removesuffix(".py"))
    return left


def unplaced(text: str) -> list[str]:
    """The python steps of the gate in neither IN_CI nor UNNAMED: a new one must not pass unseen."""
    found = (path for job in gate_texts(text) for path in STEP_SCRIPT.findall(job))
    return sorted({path for path in found if path not in IN_CI and path not in UNNAMED})


def ci_script(ctx: Context, path: str) -> StepResult:
    """One script as its job runs it, with the base of the pull request; named by its file."""
    name = path.rsplit("/", 1)[-1].removesuffix(".sh")
    # shortcut: the first bash on PATH; from PowerShell it may be WSL's, run from Git Bash instead.
    bash = shutil.which("bash")
    if bash is None or ctx.base is None:
        return failed(name, "pede o bash no PATH e a base do pull request")
    outcome = ctx.run([bash, path, ctx.base], ctx.root)
    if outcome.ok:
        return passed(name, *outcome.text.splitlines()[-1:])
    return failed(name, *tail(outcome.text))


def gate_run(ctx: Context) -> tuple[list[StepResult], dict[str, list[str]]]:
    """Each step of the gate in its order: run here, over the diff, or left to the CI by reason."""
    reach = scope.compute(ctx)
    results: list[StepResult] = []
    left = left_to_ci(gate_text())
    for name, step in SCOPED.items():
        if results and not results[0].ok:
            results.append(failed(name, "não rodou: o build falhou"))
        else:
            results.append(timed(step, ctx, reach))
    results += [timed(ci_script, ctx, path) for path in ci_scripts(gate_text())]
    for job, why in CI_JOBS.items():
        left.setdefault(why, []).append(job)
    if new := unplaced(gate_text()):
        results.append(
            failed(
                "portao",
                f"passo do Portão sem lugar no check.py: {', '.join(new)}",
                "ponha em IN_CI, para nomeá-lo como deixado à CI, ou em UNNAMED, com o motivo",
            )
        )
    return results, left


def render(results: Sequence[StepResult], left: dict[str, list[str]], seconds: float) -> list[str]:
    lines = [f"na CI  {', '.join(names)}: {why}" for why, names in left.items()]
    for result in results:
        first, *rest = result.details or ("",)
        lines.append(
            f"{'ok   ' if result.ok else 'FALHA'} {result.name:<15} {result.elapsed:5.1f}s  {first}"
        )
        lines += [f"        {line}" for line in rest]
    bad = [r.name for r in results if not r.ok]
    verdict = "reprovado em " + ", ".join(bad) if bad else "tudo certo para o push"
    return [*lines, f"--- {verdict} ({seconds:.0f}s)"]


def main(argv: Sequence[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="Verificação local antes do push")
    parser.add_argument("--base", default="origin/main", help="ref de comparação (origin/main)")
    base = parser.parse_args(argv).base
    out_dir = ROOT / OUTPUT_DIRECTORY
    out_dir.mkdir(exist_ok=True)
    ctx = Context(ROOT, out_dir, run_process, base)
    if not ctx.run(["git", "rev-parse", "--verify", "--quiet", f"{base}^{{commit}}"], ROOT).ok:
        print(f"a base {base} não existe: rode `git fetch origin main` ou passe --base <ref>")
        return 1
    start = time.monotonic()
    left: dict[str, list[str]] = {}
    try:
        with machine_lock.machine_lock(machine_lock.lock_path(), partial(print, flush=True)):
            results, left = gate_run(ctx)
    except TimeoutError as busy:
        results = [failed("trava", str(busy))]
    results += [timed(docs, ctx), timed(ruff_tools, ctx), timed(commit_titles.run, ctx)]
    lines = render(results, left, time.monotonic() - start)
    (ROOT / LOG).write_text("\n".join(lines) + "\n", encoding="utf-8")
    if len(lines) > REPORT_LINES:
        lines = [*lines[: REPORT_LINES - 2], f"... (resto em {LOG})", lines[-1]]
    print("\n".join(lines))
    return 0 if all(result.ok for result in results) else 1


if __name__ == "__main__":
    sys.exit(main())
