#!/usr/bin/env python3
"""The mutation of the critical modules, as the jobs of the CI call it (decisões 0059 e 0062):

    python tools/ci/mutate.py --modules [--base REF]   the matrix, a JSON list of jobs
    python tools/ci/mutate.py --module JOB [--base REF] one job, `Módulo` or `Módulo@N/M`

With --base, the matrix keeps only the jobs the diff reaches and the job mutates only the files of
the module the diff has; the reasons of the matrix go to stderr. The job prints the verdict in the
lines the nightly issue and the remote build read (`sobrevivente:`). Exit 0 only when it passes.
"""

from __future__ import annotations

import argparse
import io
import json
import sys
import time
from dataclasses import replace
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.append(str(ROOT / "tools"))

from ci.mutation import mutation, mutation_diff  # noqa: E402
from steps.common import OUTPUT_DIRECTORY, Context, StepResult, run_process  # noqa: E402
from steps.downloads import retrying, retrying_for  # noqa: E402


def modules(base: str | None) -> int:
    """The jobs of the matrix as JSON; with ``base``, the ones the diff reaches; 1 when none."""
    names, problems = mutation.names(ROOT)
    if problems:
        print("\n".join(problems))
        return 1
    reasons = ["todos os módulos: não é pull request"]
    if base:
        ctx = Context(ROOT, ROOT / OUTPUT_DIRECTORY, run_process, base)
        names, reasons = mutation_diff.select(ctx)
    print("\n".join(reasons), file=sys.stderr)
    print(json.dumps(names, ensure_ascii=False))
    return 0


def report(result: StepResult) -> int:
    """The verdict of the job, with one detail per line."""
    print(f"{'OK   ' if result.ok else 'FALHA'}  {result.name:<12} {result.elapsed:7.1f} s")
    for line in result.details:
        print(f"       {line}")
    if not result.ok:
        print(f"\nFALHOU — 1 de 1 passos reprovaram: {result.name}")
        return 1
    print(f"\nOK — 1 passos, {result.elapsed:.1f} s")
    return 0


def module(job: str, base: str | None) -> int:
    """Mutates one job of the matrix and judges it."""
    ctx = Context(
        ROOT, ROOT / OUTPUT_DIRECTORY, retrying(run_process), base, retrying_for(run_process), job
    )
    started = time.perf_counter()
    try:
        result = mutation.run(ctx)
    except Exception as error:  # last level: a defect must still print a readable line
        print(f"ERRO — defeito da mutação: {type(error).__name__}: {error}")
        return 1
    return report(replace(result, elapsed=time.perf_counter() - started))


def main(argv: list[str] | None = None) -> int:
    for stream in (sys.stdout, sys.stderr):  # cp1252 cannot encode every module name
        if isinstance(stream, io.TextIOWrapper):
            stream.reconfigure(encoding="utf-8")
    parser = argparse.ArgumentParser(description="Muta os módulos críticos.")
    chosen = parser.add_mutually_exclusive_group(required=True)
    chosen.add_argument("--modules", action="store_true", help="imprime a matriz em JSON")
    chosen.add_argument("--module", metavar="JOB", help="muta um job da matriz")
    parser.add_argument("--base", help="ref de comparação (ex.: origin/main)")
    args = parser.parse_args(argv)
    return modules(args.base) if args.modules else module(args.module, args.base)


if __name__ == "__main__":
    sys.exit(main())
