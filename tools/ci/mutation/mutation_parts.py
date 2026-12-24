"""The parts a critical core area may be mutated in: `Core.Persistence.Content@2/3` is the second of
three jobs of one area, each mutating only its share of the code with the same test project, the
same ceiling and the same survivor limit. The unit of the split is the slice of a file, cut between
the members of its types (`mutation_members`), weighted by its tokens; the heaviest slice goes
first to the part it adds least to, so the split depends on nothing but the files and every slice
belongs to exactly one part (#585: dealt in turn by count, one part got 40 mutants)."""

from __future__ import annotations

import heapq
import re
from collections.abc import Iterable
from dataclasses import dataclass
from functools import lru_cache

from .mutation_cost import COVERAGE, SUITE_MUTANT, Cost
from .mutation_members import UNBOUNDED

SEPARATOR = "@"
SHAPE = re.compile(r"([1-9][0-9]*)/([1-9][0-9]*)")


@dataclass(frozen=True)
class Part:
    """The ``number``-th of ``of`` parts of an area, counted from 1."""

    number: int
    of: int

    @property
    def label(self) -> str:
        return f"{self.number}/{self.of}"

    def holds(self, count: int) -> bool:
        """Whether this is one of the ``count`` parts an area of that many parts is run in."""
        return self.of == count and self.number <= count


def module_name(prefix: str, part: Part | None) -> str:
    """The name CI hands to ``--module``: the prefix, with the part when the area has several."""
    return prefix if part is None else f"{prefix}{SEPARATOR}{part.label}"


def split_module(module: str | None) -> tuple[str | None, Part | None, str | None]:
    """The prefix and the part a ``--module`` names, and the problem when the part is malformed."""
    if module is None or SEPARATOR not in module:
        return module, None, None
    prefix, _, shape = module.partition(SEPARATOR)
    found = SHAPE.fullmatch(shape)
    if found is None:
        shape_of = f"`{module}`: a parte tem a forma `{SEPARATOR}N/M`, com inteiros positivos"
        return prefix, None, shape_of
    return prefix, Part(int(found[1]), int(found[2])), None


@dataclass(frozen=True, order=True)
class Slice:
    """The characters ``start`` to ``end`` of a file, as Stryker counts them, minus the nodes inside
    each of ``pieces``: the spans a member was cut into (`mutation_inside`), slices of their own."""

    file: str
    start: int
    end: int
    weight: int = 1
    pieces: tuple[tuple[int, int], ...] = ()


def dealt(slices: list[Slice], part: Part) -> list[Slice]:
    """The slices of one part, as ``layout`` places them."""
    ordered = sorted(slices, key=lambda s: (-s.weight, s.file, s.start))
    places = layout(tuple((int(piece.weight), covered(piece)) for piece in ordered), part.of)
    return sorted(p for p, n in zip(ordered, places, strict=True) if n == part.number - 1)


@lru_cache(maxsize=8)
def layout(ordered: tuple[tuple[int, bool], ...], parts: int) -> tuple[int, ...]:
    """The part of each slice, given as its weight and whether it needs the coverage, the heaviest
    first: the slices that need the coverage of each test in parts of their own, as many as make
    the heaviest part cost least, when that spares it more than a mutant of the suite (#935);
    otherwise each slice to the part with the least weight."""
    weights = [weight for weight, _ in ordered]
    needs = [need for _, need in ordered]
    together = spread(weights, parts)
    if parts == 1 or all(needs) or not any(needs):
        return tuple(together)
    split_up = min(
        (apart(weights, needs, parts, plain) for plain in range(1, parts)),
        key=lambda places: cost(weights, places, needs, parts),
    )
    saved = cost(weights, together, needs, parts) - cost(weights, split_up, needs, parts)
    return tuple(split_up if saved > SUITE_MUTANT else together)


def spread(weights: list[int], parts: int) -> list[int]:
    """The part of each weight, the heaviest first: the one with the least weight so far, the
    first of them on a tie."""
    heap = [(0, number) for number in range(parts)]
    places: list[int] = []
    for weight in weights:
        load, number = heapq.heappop(heap)
        places.append(number)
        heapq.heappush(heap, (load + weight, number))
    return places


def apart(weights: list[int], needs: list[bool], parts: int, plain: int) -> list[int]:
    """The weights that need the coverage spread in the first ``plain`` parts, the rest after."""
    first = iter(spread([w for w, need in zip(weights, needs, strict=True) if need], plain))
    rest = spread([w for w, need in zip(weights, needs, strict=True) if not need], parts - plain)
    after = iter(rest)
    return [next(first) if need else plain + next(after) for need in needs]


def cost(weights: list[int], places: list[int], needs: list[bool], parts: int) -> int:
    """What the heaviest part weighs, with ``COVERAGE`` when one of its slices needs it."""
    loads = [0] * parts
    covering = [False] * parts
    for weight, number, need in zip(weights, places, needs, strict=True):
        loads[number] += weight
        covering[number] = covering[number] or need
    return max(load + COVERAGE * has for load, has in zip(loads, covering, strict=True))


def covered(piece: Slice) -> bool:
    """Whether the part of the slice captures the coverage of each test: not for an inert slice,
    nor for one of the suite that runs in every test; a static initializer needs it, the only
    thing that tells Stryker its mutants are static (#1051)."""
    cost = piece.weight
    return not (isinstance(cost, Cost) and (cost.inert or (cost.suite and not cost.once)))


def inert(slices: list[Slice]) -> bool:
    """Whether a part holds slices and none of them any code Stryker could mutate."""
    return bool(slices) and all(isinstance(p.weight, Cost) and p.weight.inert for p in slices)


def bare(slices: list[Slice]) -> bool:
    """Whether a part can skip the coverage of each test: none of its slices needs it."""
    return not any(covered(piece) for piece in slices)


def share(slices: list[Slice], part: Part) -> tuple[str, ...]:
    """The mutate patterns of one part: the slices of a file in a pattern of its own with one span
    each, and a whole file as its bare path; then the pieces of its members that other parts run,
    as excluded."""
    mine = dealt(slices, part)
    files = dict.fromkeys(piece.file for piece in mine)
    held = {file: [piece for piece in mine if piece.file == file] for file in files}
    away = {file: elsewhere(pieces) for file, pieces in held.items()}
    return (
        *(pattern(file, joined(pieces)) for file, pieces in held.items()),
        *(f"!{file}{ranges(spans)}" for file, spans in away.items() if spans),
    )


def elsewhere(mine: list[Slice]) -> list[tuple[int, int]]:
    """The pieces of the members in ``mine`` that are not in it themselves."""
    here = {(piece.start, piece.end) for piece in mine}
    return [span for member in mine for span in member.pieces if span not in here]


def joined(mine: list[Slice]) -> list[Slice]:
    """``mine`` without the pieces whose member is there too, which already holds them."""
    within = {span for member in mine for span in member.pieces}
    return [piece for piece in mine if (piece.start, piece.end) not in within]


def ranges(spans: Iterable[Iterable[int]]) -> str:
    """The spans as a pattern writes them: ``{0..120}{300..480}``."""
    return "".join("{{{}..{}}}".format(*span) for span in spans)


def pattern(file: str, pieces: list[Slice]) -> str:
    """The pattern for ``pieces`` of one ``file``: ``File.cs{0..120}{300..480}``; slices that touch
    are one span, and a file whole in the part is its bare path."""
    spans: list[list[int]] = []
    for piece in pieces:
        if spans and spans[-1][1] == piece.start:
            spans[-1][1] = piece.end
        else:
            spans.append([piece.start, piece.end])
    if spans == [[0, UNBOUNDED]]:
        return file
    return file + ranges(spans)


def parts_of(count: int) -> tuple[Part | None, ...]:
    """The parts an area of ``count`` parts runs in; none to name when it is a single part."""
    return (None,) if count == 1 else tuple(Part(n, count) for n in range(1, count + 1))


def portion(parts: int, every: list[Slice]) -> int:
    """How many parts the area takes: those its file asks for, never more parts than slices, and
    always one."""
    return max(1, min(parts, len(every))) if sum(piece.weight for piece in every) else 1
