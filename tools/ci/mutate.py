#!/usr/bin/env python3
"""The mutation of the critical modules, whole, as the jobs of the CI call it (decisão 0082):

    python tools/ci/mutate.py --modules       the matrix, a JSON list of jobs
    python tools/ci/mutate.py --module JOB    one job, `Módulo` or `Módulo@N/M`

The reason of the matrix goes to stderr. The job prints the verdict in the lines the nightly issue
reads (`sobrevivente:`). Exit 0 only when it passes.
"""

from __future__ import annotations

import argparse
import json
import sys
import time
from dataclasses import replace
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.append(str(ROOT / "tools"))

from ci.mutation import mutation  # noqa: E402
from ci.shared.common import OUTPUT_DIRECTORY, Context, run_process  # noqa: E402
from ci.shared.downloads import retrying, retrying_for  # noqa: E402
from ci.shared.step import print_utf8, report  # noqa: E402


def modules() -> int:
    """The jobs of the matrix as JSON; 1 when the areas give none."""
    names, problems = mutation.names(ROOT)
    if problems:
        print("\n".join(problems))
        return 1
    print("todos os módulos: não é pull request", file=sys.stderr)
    print(json.dumps(names, ensure_ascii=False))
    return 0


def module(job: str) -> int:
    """Mutates one job of the matrix and judges it."""
    ctx = Context(
        ROOT, ROOT / OUTPUT_DIRECTORY, retrying(run_process), None, retrying_for(run_process), job
    )
    started = time.perf_counter()
    try:
        result = mutation.run(ctx)
    except Exception as error:  # last level: a defect must still print a readable line
        print(f"ERRO — defeito da mutação: {type(error).__name__}: {error}")
        return 1
    return report(replace(result, elapsed=time.perf_counter() - started))


def main(argv: list[str] | None = None) -> int:
    print_utf8()
    parser = argparse.ArgumentParser(description="Muta os módulos críticos.")
    chosen = parser.add_mutually_exclusive_group(required=True)
    chosen.add_argument("--modules", action="store_true", help="imprime a matriz em JSON")
    chosen.add_argument("--module", metavar="JOB", help="muta um job da matriz")
    args = parser.parse_args(argv)
    return modules() if args.modules else module(args.module)


if __name__ == "__main__":
    sys.exit(main())
