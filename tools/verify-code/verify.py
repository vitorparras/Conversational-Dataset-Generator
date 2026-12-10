#!/usr/bin/env python3
"""Verifies the code of the repository with one command: the same steps, in the same order, as CI.

The workflow .github/workflows/verify-code.yml calls this script with the steps of each job; a test
in tools/verify-code/tests reads that file and fails if its order drifts from the one printed here.
The steps of the pull request gate are the ones of the jobs its `gate` job needs (`gate_steps`).
Standard library only; the steps run `dotnet`, `uv`, `git`, `gitleaks`, `trivy`, `semgrep`, `ruff`,
`pyright` and `pip-audit`. Exit code 0 only if every step that ran passed; 2 for a usage error.
"""

from __future__ import annotations

import argparse
import io
import json
import re
import sys
import time
from collections.abc import Callable
from dataclasses import dataclass, replace
from itertools import takewhile
from pathlib import Path

from steps import (
    ai_attribution,
    build_core,
    build_service,
    changes,
    coverage_by_area,
    dependencies,
    floors,
    format_core,
    lint_service,
    lint_tools,
    migration_order,
    mutation,
    mutation_diff,
    offline_start,
    package,
    pr_size,
    properties,
    ruler_proof,
    secrets,
    static_analysis,
    test_architecture,
    test_core,
    test_real_service,
    test_service,
    test_tools,
    tested_tree,
    trivy,
)
from steps.common import OUTPUT_DIRECTORY, Context, StepResult, run_process
from steps.downloads import retrying, retrying_for

ROOT = Path(__file__).resolve().parents[2]


@dataclass(frozen=True)
class StepSpec:
    """A step by name, the function that runs it and whether it needs a base ref."""

    name: str
    run: Callable[[Context], StepResult]
    needs_base: bool = False


STEPS: tuple[StepSpec, ...] = (
    StepSpec(build_core.NAME, build_core.run),
    StepSpec(test_core.NAME, test_core.run),
    StepSpec(test_core.DATABASE_NAME, test_core.run_database),
    StepSpec(test_architecture.NAME, test_architecture.run),
    StepSpec(test_architecture.CANARIES_NAME, test_architecture.run_canaries),
    StepSpec(test_real_service.NAME, test_real_service.run),
    StepSpec(format_core.NAME, format_core.run),
    StepSpec(lint_tools.NAME, lint_tools.run),
    StepSpec(test_tools.NAME, test_tools.run),
    StepSpec(build_service.NAME, build_service.run),
    StepSpec(test_service.NAME, test_service.run),
    StepSpec(coverage_by_area.NAME, coverage_by_area.run),
    StepSpec(floors.NAME, floors.run),
    StepSpec(lint_service.NAME, lint_service.run),
    StepSpec(properties.NAME, properties.run),
    StepSpec(package.NAME, package.run),
    StepSpec(offline_start.NAME, offline_start.run),
    StepSpec(mutation.NAME, mutation.run),
    StepSpec(ruler_proof.NAME, ruler_proof.run),
    StepSpec(dependencies.NAME, dependencies.run),
    StepSpec(secrets.NAME, secrets.run),
    StepSpec(trivy.NAME, trivy.run),
    StepSpec(static_analysis.NAME, static_analysis.run),
    StepSpec(pr_size.NAME, pr_size.run, needs_base=True),
    StepSpec(migration_order.NAME, migration_order.run, needs_base=True),
    StepSpec(ai_attribution.NAME, ai_attribution.run, needs_base=True),
)


def job_text(text: str, name: str) -> str:
    """One job under `jobs:`, from its key up to the next job; a missing job is an error."""
    jobs = text[match.end() :] if (match := re.search(r"^jobs:\n", text, re.MULTILINE)) else ""
    found = re.search(rf"^  {re.escape(name)}:\n", jobs, re.MULTILINE)
    if not found:
        raise ValueError(f"o workflow não tem o job `{name}` em `jobs:`")
    following = re.search(r"^  [\w-]+:\n", jobs[found.end() :], re.MULTILINE)
    return jobs[found.start() : found.end() + following.start() if following else None]


def steps_per_run(text: str) -> list[list[str]]:
    """The step names after `--step` in each line that calls verify.py, in file order."""
    runs: list[list[str]] = []
    for line in text.splitlines():
        if "verify.py" in line and "--step" in line:
            after = line.split("--step", 1)[1].split()
            runs.append(list(takewhile(lambda token: not token.startswith(("--", "${{")), after)))
    return runs


def gate_jobs(text: str) -> list[str]:
    """The jobs the `gate` job needs; a `needs` it cannot read on one line is an error."""
    needs = re.search(r"^    needs: \[([^\]]*)\]$", job_text(text, "gate"), re.MULTILINE)
    if not needs:
        raise ValueError("o job `gate` não tem `needs: [...]` numa linha só")
    return [job.strip() for job in needs.group(1).split(",") if job.strip()]


def gate_steps(text: str) -> tuple[StepSpec, ...]:
    """The steps the jobs of the `gate` job of the workflow ``text`` run, in the order of STEPS."""
    jobs = gate_jobs(text)
    names = {name for job in jobs for run in steps_per_run(job_text(text, job)) for name in run}
    return tuple(s for s in STEPS if s.name in names)


def select(requested: list[str], has_base: bool) -> tuple[StepSpec, ...]:
    """The requested steps in CI order; with none requested, every step that needs no base."""
    if requested:
        return tuple(s for s in STEPS if s.name in requested)
    return tuple(s for s in STEPS if has_base or not s.needs_base)


def run_steps(specs: tuple[StepSpec, ...], ctx: Context) -> tuple[StepResult, ...]:
    """Runs every step, timing each one; a failure does not stop the ones after it."""
    results: list[StepResult] = []
    for spec in specs:
        started = time.perf_counter()
        result = spec.run(ctx)
        results.append(replace(result, elapsed=time.perf_counter() - started))
    return tuple(results)


def report(results: tuple[StepResult, ...]) -> int:
    """Prints one block per step and a summary line; returns the exit code."""
    for result in results:
        status = "OK   " if result.ok else "FALHA"
        print(f"{status}  {result.name:<12} {result.elapsed:7.1f} s")
        for line in result.details:
            print(f"       {line}")
    failures = [r.name for r in results if not r.ok]
    if failures:
        print(
            f"\nFALHOU — {len(failures)} de {len(results)} passos reprovaram: {', '.join(failures)}"
        )
        return 1
    print(f"\nOK — {len(results)} passos, {sum(r.elapsed for r in results):.1f} s")
    return 0


def _print_utf8() -> None:
    """Prints UTF-8 whatever the console code page: cp1252 cannot encode every reported change."""
    for stream in (sys.stdout, sys.stderr):
        if isinstance(stream, io.TextIOWrapper):
            stream.reconfigure(encoding="utf-8")


def print_mutation_modules(base: str | None) -> int:
    """The critical modules as a JSON list for the matrix of the CI; with ``base``, only the ones
    the diff reaches (the reasons go to stderr); 1 when the areas give none."""
    modules, problems = mutation.names(ROOT)
    if problems:
        print("\n".join(problems))
        return 1
    reasons = ["todos os módulos: não é pull request"]
    if base:
        ctx = Context(ROOT, ROOT / OUTPUT_DIRECTORY, run_process, base)
        modules, reasons = mutation_diff.select(ctx)
    print("\n".join(reasons), file=sys.stderr)
    print(json.dumps(modules, ensure_ascii=False))
    return 0


def print_changes(
    base: str | None, sha: str | None, repository: str | None, codeql: bool = False
) -> int:
    """The CI output lines (`heavy=...`, and the run to promote); the reasons go to stderr."""
    ctx = Context(ROOT, ROOT / OUTPUT_DIRECTORY, run_process, base)
    found = tested_tree.tested(ctx, repository, sha) if sha and repository else None
    if found:
        print(f"heavy=false\ntested_run={found.run}\ntested_head={found.head}")
        print("promote=" + " ".join(found.promote))
        return 0
    decision = changes.verdict(ctx, dispense_verifier=not codeql)
    for reason in decision.reasons:
        print(reason, file=sys.stderr)
    print(decision.output)
    return 0


def usage_error(requested: list[str], module: str | None) -> str | None:
    """Why the request cannot run: a step that does not exist, or a module for other steps."""
    unknown = [n for n in requested if n not in {s.name for s in STEPS}]
    if unknown:
        return f"passo desconhecido: {', '.join(unknown)} (veja --list)"
    if module and requested and mutation.NAME not in requested:
        asked = ", ".join(requested)
        return f"--module só vale para o passo {mutation.NAME}; passos pedidos: {asked}"
    return None


def build_parser() -> argparse.ArgumentParser:
    """The command line: the steps to run, and the flags that print what the CI reads."""
    parser = argparse.ArgumentParser(description="Verifica o código do repositório.")
    parser.add_argument("--list", action="store_true", help="lista os passos, na ordem da CI")
    parser.add_argument("--step", nargs="+", default=[], metavar="NAME", help="passos a rodar")
    parser.add_argument(
        "--module", help="módulo crítico, ou parte dele (`Módulo@N/M`), que o passo mutation roda"
    )
    parser.add_argument(
        "--mutation-modules",
        action="store_true",
        help="imprime em JSON os módulos críticos, a matriz do CI (com --base, só os do diff)",
    )
    parser.add_argument(
        "--changes",
        action="store_true",
        help="imprime heavy=true ou heavy=false: o diff de --base pede os jobs pesados do código?",
    )
    parser.add_argument(
        "--codeql",
        action="store_true",
        help="com --changes: classifica para o CodeQL, que analisa tools/verify-docs",
    )
    parser.add_argument(
        "--tested-sha", help="com --changes: um PR verde testou a árvore do commit?"
    )
    parser.add_argument("--repository", help="com --tested-sha: dono/nome do repositório")
    parser.add_argument("--base", help="ref de comparação para pr_size (ex.: origin/main)")
    parser.add_argument("--previous", type=Path, help="by-area.md anterior: floors avisa queda")
    parser.add_argument(
        "--head-only",
        action="store_true",
        help="secrets: só o histórico que leva ao HEAD, não todas as branches do clone",
    )
    return parser


def main(argv: list[str] | None = None) -> int:
    _print_utf8()
    args = build_parser().parse_args(argv)
    if args.list:
        print("\n".join(s.name for s in STEPS))
        return 0
    if args.mutation_modules:
        return print_mutation_modules(args.base)
    if args.changes:
        return print_changes(args.base, args.tested_sha, args.repository, args.codeql)
    refusal = usage_error(args.step, args.module)
    if refusal:
        print(refusal)
        return 2
    ctx = Context(
        ROOT,
        ROOT / OUTPUT_DIRECTORY,
        retrying(run_process),
        args.base,
        args.previous,
        retrying_for(run_process),
        args.module,
        args.head_only,
    )
    try:
        return report(run_steps(select(args.step, args.base is not None), ctx))
    except Exception as error:  # last level: a defect must still print a readable line
        print(f"ERRO — defeito do verificador: {type(error).__name__}: {error}")
        return 1


if __name__ == "__main__":
    sys.exit(main())
