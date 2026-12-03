#!/usr/bin/env python3
"""What the remote build compiles and formats for the branch in the current directory:
`python remote_build.py "<test projects asked for, separated by ;>"` prints the step outputs.
It needs tools/verify-code in PYTHONPATH."""

from __future__ import annotations

import sys
from collections.abc import Sequence
from pathlib import Path

import dotnet_steps
import scope
from steps import changes
from steps.common import OUTPUT_DIRECTORY, Context, run_process

WORKFLOW = ".github/workflows/build-remoto.yml"
ARCHITECTURE = "Core.Tests.Architecture"  # its rules cover the whole repository


def outputs(ctx: Context, asked: Sequence[str]) -> list[str]:
    reach = scope.compute(ctx)
    paths = changes.changed_paths(ctx)
    if reach.everything or not paths or WORKFLOW in paths or ARCHITECTURE in asked:
        return ["whole=true", "projects=", "files="]
    names = sorted({*reach.leaves, *asked})
    projects = [(ctx.root / dotnet_steps.project_file(name)).as_posix() for name in names]
    return ["whole=false", f"projects={';'.join(projects)}", f"files={';'.join(reach.files)}"]


if __name__ == "__main__":
    root = Path.cwd()
    context = Context(root, root / OUTPUT_DIRECTORY, run_process, "origin/main")
    print("\n".join(outputs(context, [name for name in sys.argv[1].split(";") if name])))
