"""Code rule 3 on the shape of a file: a short entry point."""

from __future__ import annotations

from support.code_rules import Source, Violation

MAX_ENTRY_POINT_LINES = 20
ENTRY_POINT = "__main__.py"


def entry_point_length(source: Source) -> tuple[Violation, ...]:
    """Rule 3: the entry point only calls the composition, in at most 20 lines."""
    lines = len(source.text.splitlines())
    if source.name != ENTRY_POINT or lines <= MAX_ENTRY_POINT_LINES:
        return ()
    detail = f"{lines} lines; the entry point has at most {MAX_ENTRY_POINT_LINES}"
    return (Violation("entry_point_length", source.name, 1, detail),)
