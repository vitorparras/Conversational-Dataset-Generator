"""Code rule 7: a test has no conditional, the filter of a comprehension included."""

import ast

from support.code_rules import Source, Violation


def filtered_comprehensions(source: Source) -> tuple[Violation, ...]:
    """Every comprehension with an ``if``, by the line of its variable."""
    return tuple(
        Violation("filtered_comprehension", source.name, node.target.lineno, "filters with an if")
        for node in ast.walk(source.tree)
        if isinstance(node, ast.comprehension) and node.ifs
    )
