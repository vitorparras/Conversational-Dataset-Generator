"""The graph of the code a diff touches: the projects of core/src and core/tests with their
references, and the modules of the language service with their imports, read from the files. The
mutation of a pull request (`ci.mutation.reached`) and the local scope of tools/dev walk it; a name
it cannot place (``Directory.Build.*``, ``global.json``, ``packages.lock.json``, ``uv.lock``,
``core/Core.slnx``) reaches everything.
"""

from __future__ import annotations

import ast
import re
from collections.abc import Iterable, Mapping
from fnmatch import fnmatch
from pathlib import Path, PurePosixPath, PureWindowsPath

REFERENCE = re.compile(r'<ProjectReference\s+Include="([^"]+)"')
DYNAMIC = "importlib"
BUILTINS = ("__import__", "exec", "eval")
WHOLE_NAMES = ("packages.lock.json", "global.json", "uv.lock", "Core.slnx", "Directory.")
CORE_SOURCES = "core/src"
CORE_TESTS = "core/tests"
SERVICE = "language-service"
SERVICE_SOURCES = "src"
SERVICE_TESTS = "tests"
TEST_FILES = ("test_*.py", "*_test.py")
SOURCE_TREE = f"{SERVICE}/{SERVICE_SOURCES}"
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


def units(root: Path) -> dict[str, Path]:
    """The dotted name of each Python module of the service, with its file."""
    base = root / SOURCE_TREE
    parts = {p: p.relative_to(base).with_suffix("").parts for p in sorted(base.rglob("*.py"))}
    return {".".join(n[:-1] if n[-1] == "__init__" else n): p for p, n in parts.items()}


def targets(parent: list[str], source: str) -> tuple[set[str], bool]:
    """The dotted names a module imports, relative imports resolved from the package ``parent``,
    and whether it also imports in a way the reader cannot follow (``importlib``, ``__import__``,
    a relative import above the top package, a source that does not parse)."""
    try:
        tree = ast.parse(source)
    except (SyntaxError, ValueError):
        return set(), True
    found: set[str] = set()
    opaque = False
    for node in ast.walk(tree):
        if isinstance(node, ast.Import):
            found.update(alias.name for alias in node.names)
            opaque |= any(alias.name.split(".")[0] == DYNAMIC for alias in node.names)
        elif isinstance(node, ast.ImportFrom):
            base = parent[: len(parent) - node.level + 1] if node.level else []
            module = [*base, *(node.module.split(".") if node.module else [])]
            opaque |= node.level > len(parent) or (node.module or "").split(".")[0] == DYNAMIC
            found.add(".".join(module))
            found.update(f"{'.'.join(module)}.{alias.name}" for alias in node.names)
        elif isinstance(node, ast.Name):
            opaque |= node.id in BUILTINS
        elif isinstance(node, ast.Attribute):
            opaque |= node.attr in BUILTINS
        elif isinstance(node, ast.Constant):
            opaque |= node.value == BUILTINS[0]
    return found, opaque


def scanned(known: Mapping[str, Path]) -> dict[str, tuple[set[str], bool]]:
    """What each module of the service imports and whether the reader can follow all of it."""
    found: dict[str, tuple[set[str], bool]] = {}
    for name, path in known.items():
        parent = name.split(".") if path.name == "__init__.py" else name.split(".")[:-1]
        found[name] = targets(parent, path.read_text(encoding="utf-8", errors="replace"))
    return found


def opaque(known: Mapping[str, Path]) -> list[str]:
    """The modules of the service whose imports the reader cannot resolve."""
    return sorted(name for name, (_, doubt) in scanned(known).items() if doubt)


def imports(known: Mapping[str, Path]) -> dict[str, set[str]]:
    """The modules of the service each one imports, with the packages those imports run through."""
    edges: dict[str, set[str]] = {}
    for name, (names, _) in scanned(known).items():
        edges[name] = {
            ".".join(parts[:n])
            for parts in (imported.split(".") for imported in names)
            for n in range(1, len(parts) + 1)
            if ".".join(parts[:n]) in known
        } - {name}
    return edges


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


def in_service(root: Path, path: str, known: Mapping[str, Path]) -> tuple[str, str] | None:
    """The module or test of the language service a changed path is, or None. A test the head no
    longer has is none: what it killed is gone, so the whole ruler runs."""
    pure = PurePosixPath(path)
    unit = ".".join(pure.with_suffix("").parts[2:]).removesuffix(".__init__")
    if path.startswith(f"{SOURCE_TREE}/") and pure.suffix == ".py" and unit in known:
        return "unit", unit
    tests = f"{SERVICE}/{SERVICE_TESTS}/"
    named = any(fnmatch(pure.name, g) for g in TEST_FILES)
    if path.startswith(tests) and named and (root / path).is_file():
        return "test", path.removeprefix(f"{SERVICE}/")
    return None


def project_of(path: str, graph: Graph) -> str | None:
    parts = PurePosixPath(path).parts
    inside = parts[:2] in CORE_TREES and len(parts) > PROJECT_FILE
    return parts[2] if inside and parts[2] in graph else None
