#!/usr/bin/env python3
"""Judges the line coverage of each area of docs/operacao/areas against its floor, over the report
ReportGenerator merged: `python tools/ci/floors.py <merged Cobertura.xml> <report it read>...`.

A file line counts once, as run when any copy of it ran. Fails: an area under its floor (the
share cut, never rounded up to it), an area whose project is on disk with no line read, measured
code no area owns, a production project or package no area owns, a first-level folder or module
its area does not enumerate after `Absorve:` or a name enumerated that is gone, a C# namespace in
another area than its folder, and no report or one that does not read: ReportGenerator skips such
a report and exits 0, so each one it read is read here again.
"""

from __future__ import annotations

import os
import sys
from collections.abc import Sequence
from dataclasses import dataclass
from pathlib import Path
from xml.etree import ElementTree

ROOT = Path(__file__).resolve().parents[2]
# The reader of the areas stays in tools/verify-code, where the mutation step also uses it.
sys.path.append(str(ROOT / "tools" / "verify-code"))

from steps import namespace_folder  # noqa: E402
from steps.areas_doc import EXEMPT, FOLDER, WHOLE, Area, area_of, read_areas, within  # noqa: E402
from steps.namespace_folder import BUILD_OUTPUT  # noqa: E402

SUMMARY = "GITHUB_STEP_SUMMARY"
UNOWNED = "(sem área)"
# The first folder of a module's path that starts its dotted name.
PYTHON_ROOTS = ("language_service", "tools")
MEASURED_ROOTS = ("Core", *PYTHON_ROOTS)
Lines = dict[tuple[str, int], tuple[str, bool]]


@dataclass(frozen=True)
class Tree:
    """A folder of production projects or packages, their unit prefix and the file marking one;
    ``code`` globs its sources, ``nested`` says the first level is inside each project (C#)."""

    folder: str
    prefix: str
    marker: str
    code: str
    nested: bool


TREES = (
    Tree("core/src", "", "*.csproj", "*.cs", nested=True),
    Tree(
        "language-service/src/language_service", "language_service.", "__init__.py", "*.py", False
    ),
)


def unit_of(root: Path, package: str, name: str, filename: str) -> str:
    """A module by its path from its first root folder; a class by its namespace, under its
    assembly when outside it; empty for a module outside the repository."""
    if not filename.endswith(".py"):
        return name if within(name, package) else f"{package}.{name}"
    path = root / filename
    parts = path.relative_to(root).with_suffix("").parts if path.is_relative_to(root) else ()
    start = next((i for i, part in enumerate(parts) if part in PYTHON_ROOTS), len(parts))
    return ".".join(parts[start:])


def read_lines(root: Path, merged: Path) -> Lines:
    """The unit of each file line and whether any copy of it ran; method copies are not read."""
    found: Lines = {}
    for package in ElementTree.parse(merged).getroot().iter("package"):
        for element in package.iter("class"):
            filename = element.get("filename", "")
            unit = unit_of(root, package.get("name", ""), element.get("name", ""), filename)
            for line in element.findall("lines/line"):
                key = (filename, int(line.get("number", "0")))
                earlier, hit = found.get(key), int(line.get("hits", "0")) > 0
                found[key] = (earlier[0], earlier[1] or hit) if earlier else (unit, hit)
    return found


def share(covered: int, coverable: int) -> str:
    return f"{100 * covered / coverable if coverable else 0.0:.1f} %".replace(".", ",")


def judge(area: Area, covered: int, coverable: int, unread: bool) -> tuple[list[str], list[str]]:
    """The failures and the notes of one measured area against its floor."""
    if area.floor is None:
        return [], [f"{area.name}: {EXEMPT}, nada se compara (medido {share(covered, coverable)})"]
    if coverable == 0 and unread:
        return [f"{area.name}: código sem medição: nenhum relatório cobre `{area.prefix}`"], []
    if coverable == 0:
        empty = f"sem código (0 de 0); o piso de {area.floor} % vale quando houver linha"
        return [], [f"{area.name}: {empty}"]
    if covered * WHOLE < area.floor * coverable:
        cut = f"{covered * 1000 // coverable / 10:.1f} %".replace(".", ",")
        below = f"{area.name}: medido {cut}, abaixo do piso de {area.floor} %"
        return [f"{below} ({covered} de {coverable} linhas)"], []
    return [], [f"{area.name}: {share(covered, coverable)} atende ao piso de {area.floor} %"]


def children(root: Path, tree: Tree) -> tuple[str, ...]:
    """The folders right under the tree's folder that hold its marker file, by name."""
    folder = root / tree.folder
    found = folder.iterdir() if folder.is_dir() else iter(())
    return tuple(sorted(path.name for path in found if any(path.glob(tree.marker))))


def unread(root: Path, area: Area, units: set[str]) -> bool:
    """Whether the area is a project or package on disk of which no report read a single line."""
    on_disk = any(
        area.prefix.removeprefix(tree.prefix) in children(root, tree)
        for tree in TREES
        if area.prefix.startswith(tree.prefix)
    )
    return on_disk and not any(within(unit, area.prefix) for unit in units)


def orphans(root: Path, areas: tuple[Area, ...]) -> list[str]:
    """A failure for each production project or package that no area of the document owns."""
    rule = f"sem área em {FOLDER}; o arquivo da área entra no mesmo pull request que o cria"
    return [
        f"{tree.folder}/{name}/: {rule}"
        for tree in TREES
        for name in children(root, tree)
        if area_of(f"{tree.prefix}{name}", areas) is None
    ]


def holds_code(path: Path, tree: Tree) -> bool:
    """Whether a first-level entry is a source module or a folder with source below it."""
    if path.name in BUILD_OUTPUT or path.name.startswith("__"):
        return False
    return (
        any(path.rglob(tree.code)) if path.is_dir() else not tree.nested and path.match(tree.code)
    )


def first_level(root: Path, tree: Tree) -> list[tuple[str, str]]:
    """The (path, unit) of each folder or module right under a project, or under the package."""
    found: list[tuple[str, str]] = []
    for parent in children(root, tree) if tree.nested else ("",):
        folder, unit = root / tree.folder / parent, f"{tree.prefix}{parent}".rstrip(".")
        for path in sorted(folder.iterdir()) if folder.is_dir() else ():
            if holds_code(path, tree):
                shown = path.relative_to(root).as_posix() + "/" * path.is_dir()
                found.append((shown, f"{unit}.{path.stem}"))
    return found


def unlisted(root: Path, areas: tuple[Area, ...]) -> list[str]:
    """A failure for each first-level folder or module without an area of its own that its area
    does not enumerate after `Absorve:`, and for each name enumerated that is gone."""
    found = [item for tree in TREES for item in first_level(root, tree)]
    rule = f"sem arquivo em {FOLDER} nem enumerada em `Absorve:` no arquivo de"
    # A project or package no area owns is named by `orphans`, not here.
    missing = [
        f"{path}: {rule} `{owner.prefix}`"
        for path, unit in found
        if (owner := area_of(unit, areas)) is not None
        and owner.prefix != unit
        and unit.rsplit(".", 1)[1] not in owner.absorbs
    ]
    on_disk = {unit for _, unit in found}
    stale = "e não existe mais; tire-o da lista"
    return missing + [
        f"{FOLDER}/{area.prefix}.md: `{name}` em `Absorve:` {stale}"
        for area in areas
        for name in area.absorbs
        if f"{area.prefix}.{name}" not in on_disk
    ]


def verdicts(root: Path, merged: Path, reports: Sequence[Path]) -> tuple[list[str], list[str]]:
    """The failures and the notes of the whole judgement."""
    table, misplaced = read_areas(root), list(namespace_folder.check(root))
    if table.problems:
        return [*table.problems, *misplaced], []
    if not reports:
        return ["nenhum relatório de cobertura: o passo não passa vazio", *misplaced], []
    try:
        for report in reports:
            ElementTree.parse(report)
        found = read_lines(root, merged)
    except (ElementTree.ParseError, OSError) as error:
        return [f"relatório de cobertura ilegível: {error}", *misplaced], []
    if not found:
        return [f"{merged}: nenhuma linha medida", *misplaced], []
    owner = {unit: area_of(unit, table.areas) for unit, _ in found.values()}
    counts: dict[str, tuple[int, int]] = {}
    for unit, hit in found.values():
        prefix = area.prefix if (area := owner[unit]) else ""
        covered, coverable = counts.get(prefix, (0, 0))
        counts[prefix] = (covered + hit, coverable + 1)
    roots = [r for r in MEASURED_ROOTS if any(within(unit, r) for unit in owner)]
    failures: list[str] = []
    notes: list[str] = []
    for area in (a for a in table.areas if any(within(a.prefix, r) for r in roots)):
        tally = counts.get(area.prefix, (0, 0))
        failed, noted = judge(area, *tally, unread(root, area, set(owner)))
        failures += failed
        notes += noted
    strays = sorted(f"`{unit}`" for unit, area in owner.items() if area is None)
    if strays:
        failures.append(f"{UNOWNED}: nenhuma área de {FOLDER} possui {', '.join(strays)}")
    failures += orphans(root, table.areas) + unlisted(root, table.areas) + misplaced
    return failures, notes


def main(args: Sequence[str], root: Path = ROOT) -> int:
    failures, notes = verdicts(root, Path(args[0]), [Path(name) for name in args[1:]])
    lines = (*failures, *notes)
    print("\n".join(lines))
    summary = os.environ.get(SUMMARY)
    if summary:
        with Path(summary).open("a", encoding="utf-8", newline="\n") as stream:
            stream.write("\n".join(("### Pisos de cobertura", "", *(f"- {x}" for x in lines), "")))
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
