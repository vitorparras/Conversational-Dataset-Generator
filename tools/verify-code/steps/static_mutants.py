"""The mutants Stryker makes in a static initializer, counted from its text: each of them runs the
whole suite, so each weighs in the parts of the mutation (#860)."""

from __future__ import annotations

import re

from steps.csharp_tokens import Token, bare_code

BOOLEANS = frozenset({"true", "false"})
#: The operators Stryker 5.0.0 mutates, in text whose strings are each a ``"``; it leaves alone the
#: ``+`` beside a string. shortcut: no ``<`` nor ``>``, which also hold generic arguments; count
#: them when a static initializer compares.
OPERATOR = re.compile(r'&&|\|\||[!=]=|\?\?|(?<![-+"])(?<!" )[-+*/%](?![-+=>])(?! ?")')
#: The initializers Stryker 5.0.0 empties: of an array, or of a ``new`` that names its type.
INITIALIZER = re.compile(r"(?:=|\bnew \w[^;={}]*) ?\{(?! ?\})")


def mutants(text: str, found: list[Token], first: int, last: int) -> int:
    """The mutants Stryker makes in ``found[first:last]``, part of a static initializer: one for
    each string, boolean, operator and initializer."""
    start = found[first - 1].end if first > 0 else 0
    end = found[last - 1].end if last > first else start
    words = sum(token.kind in BOOLEANS for token in found[first:last])
    held = bare_code(text, start, end)
    marks = len(OPERATOR.findall(held)) + len(INITIALIZER.findall(held))
    return words + held.count('"') + marks
