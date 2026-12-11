#!/usr/bin/env python3
"""Whether the heavy jobs run, as the `changes` jobs of verify-code.yml and codeql.yml read it:

    python tools/ci/changes.py [--base REF] [--codeql] [--tested-sha SHA --repository OWNER/NAME]

It prints `heavy=true` or `heavy=false` for $GITHUB_OUTPUT, and the reasons to stderr. The jobs
are dispensed only for a diff of documents no code reads (shared/changes.py), or for the push of a
tree a green pull request run recorded (shared/tested_tree.py); any error runs them. With --codeql
the docs verifier counts as code, since the analysis covers it. Exit 0 whatever the answer.
"""

from __future__ import annotations

import argparse
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.append(str(ROOT / "tools"))

from ci.shared import changes, tested_tree  # noqa: E402
from ci.shared.common import OUTPUT_DIRECTORY, Context, run_process  # noqa: E402
from ci.shared.step import print_utf8  # noqa: E402


def main(argv: list[str] | None = None) -> int:
    print_utf8()
    parser = argparse.ArgumentParser(description="Imprime heavy=true ou heavy=false para a CI.")
    parser.add_argument("--base", help="ref de comparação (ex.: origin/main)")
    parser.add_argument(
        "--codeql", action="store_true", help="classifica para o CodeQL, que analisa verify-docs"
    )
    parser.add_argument("--tested-sha", help="um PR verde testou a árvore deste commit?")
    parser.add_argument("--repository", help="com --tested-sha: dono/nome do repositório")
    args = parser.parse_args(argv)
    ctx = Context(ROOT, ROOT / OUTPUT_DIRECTORY, run_process, args.base)
    if (
        args.tested_sha
        and args.repository
        and tested_tree.tested(ctx, args.repository, args.tested_sha)
    ):
        print("heavy=false")
        return 0
    decision = changes.verdict(ctx, dispense_verifier=not args.codeql)
    for reason in decision.reasons:
        print(reason, file=sys.stderr)
    print(decision.output)
    return 0


if __name__ == "__main__":
    sys.exit(main())
