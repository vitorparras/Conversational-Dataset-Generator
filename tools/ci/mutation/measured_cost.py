"""How long the mutants of the dearest members of a file took to test, for an area whose parts the
number of tokens does not balance: Stryker runs for each mutant the tests that reach it, and nothing
in the text says how many those are."""

from __future__ import annotations

from .mutation_cost import Cost
from .seconds_content import CONTENT
from .seconds_core_ingestion import CORE_INGESTION
from .seconds_exporting import EXPORTING
from .seconds_ingestion import INGESTION
from .seconds_people import PEOPLE

#: The seconds one token weighs: what the members of the table are divided by, so that they and
#: the members weighed by their tokens add up in the same unit.
TOKEN_SECONDS = 0.6
#: The most seconds a member the table leaves out weighs, in an area of the table: every member that
#: took that long is there, and by tokens the others weighed many times their time. A new member,
#: also of a new file, weighs no more than this until the table is measured again.
UNLISTED = 10
#: The seconds the mutants of a member take on the median machine, those of the `ConfigureAwait`
#: argument aside: by the area, by the project and path of its file and by a stretch of its
#: declaration that no other member of the file holds, with every run of blanks as one space. A
#: member cut inside (`mutation_inside`) has the seconds of the rest of it and then those of each
#: piece, as many as leave none above 200 s or, short of that, the heaviest lightest. When a member
#: changes its declaration, or no longer holds that many pieces, the test of the table fails until
#: its entry is mended.
MEASURED: dict[str, dict[str, dict[str, int | tuple[int, ...]]]] = {
    "Core.Ingestion": CORE_INGESTION,
    "Core.Persistence.Content": CONTENT,
    "Core.Persistence.Content.Exporting": EXPORTING,
    "Core.Persistence.Ingestion": INGESTION,
    "Core.Persistence.People": PEOPLE,
}


def measured(
    text: str, cut: tuple[tuple[int, int, int], ...], file: str, area: str
) -> list[list[int]]:
    """The weights of the slices ``cut`` of ``file``, whose text is ``text``: the time of the table
    for a member in it, one for each of its pieces when it has them; at most ``UNLISTED`` for
    another of the same ``area``; and what the slice already weighed when the table lacks it."""
    if area not in MEASURED:
        return [[cost] for _, _, cost in cut]
    known = MEASURED[area].get(file, {})
    raw = text.encode("utf-16-le")
    held = (" ".join(raw[2 * a : 2 * b].decode("utf-16-le").split()) for a, b, _ in cut)
    return [
        next((timed(cost, known[key]) for key in known if key in stretch), [unlisted(cost)])
        for stretch, (_, _, cost) in zip(held, cut, strict=True)
    ]


def timed(cost: int, seconds: int | tuple[int, ...]) -> list[int]:
    """``cost`` with the weight of ``seconds``, or of each of them; what Stryker does with the slice
    stays."""
    every = (seconds,) if isinstance(seconds, int) else seconds
    return [like(cost, max(1, round(each / TOKEN_SECONDS))) for each in every]


def unlisted(cost: int) -> int:
    """What a member the table leaves out weighs: its tokens, up to ``UNLISTED``; one of the suite
    is not bounded, since its mutants run every test."""
    if isinstance(cost, Cost) and cost.suite:
        return cost
    return like(cost, min(cost, round(UNLISTED / TOKEN_SECONDS)))


def like(cost: int, weight: int) -> int:
    """``weight`` with what Stryker does with the slice of ``cost``."""
    if not isinstance(cost, Cost):
        return weight
    return Cost(weight, cost.suite, cost.inert, cost.once)
