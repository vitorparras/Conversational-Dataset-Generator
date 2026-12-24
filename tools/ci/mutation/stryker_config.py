"""The configuration Stryker.NET reads for one critical core module, generated on every run."""

from __future__ import annotations

import json
import re
from itertools import chain
from pathlib import Path

from .mutation_cost import SUITE_WIDE
from .mutation_members import UNBOUNDED, slices, units
from .mutation_parts import Slice, bare, ranges

CONCURRENCY = 1
SPAN = re.compile(r"\{(\d+)\.\.(\d+)\}")
#: The project from the test project Stryker gets: ``core/tests/<Tests>/<Tests>.csproj``.
TEST_DEPTH = 2


def configuration(
    project: str,
    patterns: tuple[str, ...],
    tests: tuple[Path, ...],
    skipped: tuple[str, ...] = (),
) -> str:
    """The Stryker configuration of one module; Stryker never reproves, the step judges. It sets
    no method filter: that one hides the whole call chain, so what the 017 leaves out is taken out
    by its span (``skipped``, from `excluded`). One worker in every module keeps the verdicts the
    same from one run to the next. A part whose every slice is inert or of a method every test runs
    skips the coverage of each test: Stryker runs the whole suite for each of those mutants anyway
    (#935)."""
    options = {
        "project": f"{project}.csproj",
        "test-projects": [str(path) for path in tests],
        "mutate": [*patterns, *skipped],
        "test-runner": "mtp",
        "concurrency": CONCURRENCY,
        "reporters": ["json"],
        "thresholds": {"high": 100, "low": 0, "break": 0},
    }
    if tests and suite_only(tests[0].parents[TEST_DEPTH] / "src" / project, patterns):
        options["coverage-analysis"] = "off"
    return json.dumps({"stryker-config": options}, indent=2) + "\n"


def excluded(project: Path, patterns: tuple[str, ...], method: str) -> tuple[str, ...]:
    """The patterns that take out of the files ``patterns`` name the `false` argument of ``method``,
    a span each: ``!File.cs{120..125}``. Stryker leaves out only the mutant whose node lies whole
    inside a span, so any other mutant of the line, whose node is larger, still runs."""
    argument = re.compile(rf"{re.escape(method)}\([^\S\r\n]*(false)\b")
    globs = (p.partition("{")[0] for p in patterns if not p.startswith("!"))
    found: list[str] = []
    for path in sorted({path for glob in globs for path in project.glob(glob)}):
        text = path.read_bytes().decode("utf-8-sig")
        spans = [(units(text, m.start(1)), units(text, m.end(1))) for m in argument.finditer(text)]
        if spans:
            found.append(f"!{path.relative_to(project).as_posix()}{ranges(spans)}")
    return tuple(found)


def suite_only(project: Path, patterns: tuple[str, ...]) -> bool:
    """Whether the slices of files of ``project`` the patterns name all skip the coverage (`bare`):
    a file whole or the spans of a part; never for a glob, which names a whole area, for a file
    that is not there, nor for a piece of a member, which holds no slice whole."""
    held: list[Slice] = []
    for pattern in patterns:
        name = pattern.partition("{")[0]
        path = project / name
        if "*" in name or name.startswith("!") or not path.is_file():
            return False
        spans = [(int(a), int(b)) for a, b in SPAN.findall(pattern)] or [(0, UNBOUNDED)]
        named = SUITE_WIDE.get(f"{project.name}/{name}", frozenset())
        cut = slices(path.read_bytes().decode("utf-8-sig"), named)
        whole = [[Slice(name, a, b, w) for a, b, w in cut if s <= a and b <= e] for s, e in spans]
        if not all(whole):
            return False
        held += chain.from_iterable(whole)
    return bool(held) and bare(held)
