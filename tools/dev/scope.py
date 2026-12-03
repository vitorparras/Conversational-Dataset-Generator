"""The .NET projects a diff reaches: the touched ones and those that depend on them.
A path under no project (props, `global.json`, the solution) or an unreadable diff reaches all."""

from __future__ import annotations

import posixpath
import re
from dataclasses import dataclass
from pathlib import Path, PurePosixPath, PureWindowsPath

from steps import changes, mutation_core, reach, test_core
from steps.common import Context

CORE = PurePosixPath(mutation_core.SOURCES).parts[0]
DATABASE = "Core.Tests.Database"
NOT_RUN = {"Core.Tests.Architecture": "roda o msbuild várias vezes: fica no job da CI"}
WHOLE = (*reach.WHOLE_NAMES, ".editorconfig")
LINKED = re.compile(r'<Compile\s+Include="(\.\.[^"]+)"')


@dataclass(frozen=True)
class Scope:
    everything: bool
    reached: tuple[str, ...]
    leaves: tuple[str, ...]
    tests: tuple[str, ...]
    not_run: tuple[str, ...]
    files: tuple[str, ...]


def reaches_all(path: str, graph: reach.Graph) -> bool:
    pure = PurePosixPath(path)
    unplaced = pure.parts[0] == CORE and reach.project_of(path, graph) is None
    return pure.name.startswith(WHOLE) or pure.name in WHOLE or unplaced


def csharp_files(root: Path, paths: list[str], graph: reach.Graph) -> tuple[str, ...]:
    placed = (p for p in paths if p.endswith(".cs") and reach.project_of(p, graph))
    return tuple(p for p in placed if (root / p).is_file())


def linked_sources(root: Path, csproj: Path) -> list[str]:
    folder = csproj.parent.relative_to(root).as_posix()
    links = LINKED.findall(csproj.read_text(encoding="utf-8"))
    return [posixpath.normpath(f"{folder}/{PureWindowsPath(link).as_posix()}") for link in links]


def compiling(root: Path, paths: list[str]) -> set[str]:
    """The projects that compile a changed file of another project, through a linked `Compile`."""
    projects = (root / CORE).glob("*/*/*.csproj")
    return {p.stem for p in projects if not set(paths).isdisjoint(linked_sources(root, p))}


def depending_on(graph: reach.Graph, touched: set[str]) -> set[str]:
    return {name for name in graph if reach.closure(graph, [name]) & touched}


def leaves_of(graph: reach.Graph, reached: set[str]) -> tuple[str, ...]:
    referenced = {ref for name in reached for ref in graph[name]}
    return tuple(sorted(reached - referenced))


def split_tests(root: Path, graph: reach.Graph, reached: set[str]) -> tuple[list[str], list[str]]:
    run: list[str] = []
    left: list[str] = []
    for name in sorted(reached):
        project = root / mutation_core.TESTS / name / f"{name}.csproj"
        if not project.is_file() or not test_core.is_test_project(project):
            continue
        why = NOT_RUN.get(name) or (
            "precisa do banco: fica no job rápido da CI"
            if DATABASE in reach.closure(graph, [name])
            else ""
        )
        if why:
            left.append(f"{name}: {why}")
        else:
            run.append(name)
    return run, left


def compute(ctx: Context) -> Scope:
    graph = reach.projects(ctx.root)
    found = changes.changed_paths(ctx)
    paths = [] if isinstance(found, str) else list(found)
    everything = isinstance(found, str) or any(reaches_all(path, graph) for path in paths)
    touched = {name for path in paths if (name := reach.project_of(path, graph))}
    touched |= compiling(ctx.root, paths)
    reached = set(graph) if everything else depending_on(graph, touched)
    run, left = split_tests(ctx.root, graph, reached)
    leaves, files = leaves_of(graph, reached), csharp_files(ctx.root, paths, graph)
    return Scope(everything, tuple(sorted(reached)), leaves, tuple(run), tuple(left), files)
