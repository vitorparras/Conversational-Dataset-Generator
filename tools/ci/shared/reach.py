"""The graph of the code a diff touches: the projects of core/src and core/tests with their
references, read from the files, and where the language service keeps its code and tests. The
local scope of tools/dev walks it; a name it cannot place (``Directory.Build.*``, ``global.json``,
``packages.lock.json``, ``uv.lock``, ``core/Core.slnx``) reaches everything.
"""

from __future__ import annotations

import re
from collections.abc import Iterable, Mapping
from pathlib import Path, PurePosixPath, PureWindowsPath

REFERENCE = re.compile(r'<ProjectReference\s+Include="([^"]+)"')
WHOLE_NAMES = ("packages.lock.json", "global.json", "uv.lock", "Core.slnx", "Directory.")
CORE_SOURCES = "core/src"
CORE_TESTS = "core/tests"
SERVICE = "language-service"
SERVICE_SOURCES = "src"
SERVICE_TESTS = "tests"
TEST_FILES = ("test_*.py", "*_test.py")
CORE_TREES = (("core", "src"), ("core", "tests"))
PROJECT_FILE = 3
Graph = Mapping[str, Iterable[str]]


def projects(root: Path) -> dict[str, set[str]]:
    """Each project of core/src and core/tests with the names of the projects it references."""
    found: dict[str, set[str]] = {}
    for tree in (CORE_SOURCES, CORE_TESTS):
        for csproj in sorted((root / tree).glob("*/*.csproj")):
            text = csproj.read_text(encoding="utf-8")
            found[csproj.stem] = {PureWindowsPath(p).stem for p in REFERENCE.findall(text)}
    return found


def closure(graph: Graph, start: Iterable[str]) -> set[str]:
    """The nodes ``start`` reaches through ``graph``, itself included."""
    seen: set[str] = set()
    todo = list(start)
    while todo:
        node = todo.pop()
        if node not in seen:
            seen.add(node)
            todo.extend(graph.get(node, ()))
    return seen


def project_of(path: str, graph: Graph) -> str | None:
    parts = PurePosixPath(path).parts
    inside = parts[:2] in CORE_TREES and len(parts) > PROJECT_FILE
    return parts[2] if inside and parts[2] in graph else None
