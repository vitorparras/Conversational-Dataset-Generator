"""Where a member whose mutants take too long for one part is cut inside (#1414).

Each piece is a span of its own, and the member keeps the rest: every node that crosses the edge of
a piece. Stryker takes a mutant whose node lies whole inside a span, so the part of the member hands
the pieces that other parts run as excluded, and each node is in exactly one part wherever the
edges fall."""

from __future__ import annotations

from ci.shared.csharp_tokens import tokens

from .mutation_cost import Cost
from .mutation_members import units
from .mutation_parts import Slice

#: The heaviest member that stays whole: 450 s of mutants, in tokens of ``TOKEN_SECONDS``.
LONGEST = 750
#: The most one piece should weigh, 200 s: what makes the heaviest part of
#: ``Core.Persistence.Content`` lightest in 48 parts, from the times of run 51320623106.
PIECE = 334


def inside(name: str, text: str, cut: tuple[int, int], weights: list[int]) -> list[Slice]:
    """The slices of the member at ``cut`` of the file ``name``: itself, or, above ``LONGEST``, the
    rest of it and its pieces. ``weights`` is what it weighs, or what the rest and each piece do; a
    member with no time of its own by piece splits its weight evenly. A member of the suite is not
    cut: its weight is of the coverage, not of its length."""
    start, end = cut
    total = sum(weights)
    first = weights[0]
    special = isinstance(first, Cost) and (first.suite or first.inert or first.once)
    spans = [] if special or total <= LONGEST else edges(text, start, end, -(-total // PIECE))
    if not spans:
        return [Slice(name, start, end, first if len(weights) == 1 else Cost(total))]
    apiece = weights[1:] if len(weights) == len(spans) + 1 else [total // len(spans)] * len(spans)
    rest = Cost(max(1, total - sum(apiece)))
    pieces = [Slice(name, a, b, Cost(w)) for (a, b), w in zip(spans, apiece, strict=True)]
    return [Slice(name, start, end, rest, tuple(spans)), *pieces]


def edges(text: str, start: int, end: int, count: int) -> list[tuple[int, int]]:
    """``count`` spans of about as many tokens each inside the member, or fewer when it has too few
    blanks: they begin and end at a blank between two tokens, so no two of them touch, nor do they
    touch the member next to it, and Stryker joins none."""
    member = text.encode("utf-16-le")[2 * start : 2 * end].decode("utf-16-le")
    ends = [token.end for token in tokens(member)]
    blanks = [n for n, at in enumerate(ends[:-1]) if member[at].isspace()]
    if len(blanks) <= count:
        return []
    goals = [len(ends) * n // count for n in range(1, count)]
    inner = {min(blanks[1:-1], key=lambda n, goal=goal: abs(n - goal)) for goal in goals}
    marks = [ends[n] for n in sorted({blanks[0], *inner, blanks[-1]})]
    after = [at + len(member[at:]) - len(member[at:].lstrip()) for at in marks]
    return [
        (start + units(member, a), start + units(member, b))
        for a, b in zip(after, marks[1:], strict=False)
    ]
