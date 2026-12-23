"""Tests for the cut inside a member whose mutants take too long for one part (#1414): the member
keeps what crosses the edge of a piece, and each node Stryker may mutate is in exactly one part."""

from __future__ import annotations

import itertools
import re
import unittest

from ci.mutation import measured_cost, mutation_core
from ci.mutation.mutation_cost import Cost
from ci.mutation.mutation_inside import LONGEST, PIECE, inside
from ci.mutation.mutation_members import slices
from ci.mutation.mutation_parts import Part, Slice, share
from ci.shared import areas_doc
from ci.shared.csharp_tokens import tokens

from . import fakes

FILE = "A.cs"
BODY = "\n".join(f"        if (n > {n} && Run(n)) {{ total += {n}; }}" for n in range(12))
TEXT = (
    "class A\n{\n    int Short() => 1;\n\n"
    f"    int Long(int n)\n    {{\n        var total = 0;\n{BODY}\n"
    "        return total;\n    }\n\n"
    "    int Last() => 2;\n}\n"
)
MEMBER = next((a, b) for a, b, _ in slices(TEXT) if "Long(" in TEXT[a:b])
type Node = tuple[int, int]


def holding(patterns: tuple[str, ...], file: str, node: Node) -> bool:
    """Whether Stryker takes the mutant of ``node``: whole in a span, and in no excluded one."""
    held = {True: False, False: False}
    for pattern in patterns:
        name, _, spans = pattern.partition("{")
        if name.removeprefix("!") != file:
            continue
        found = re.findall(r"(\d+)\.\.(\d+)", spans)
        inner = not spans or any(int(a) <= node[0] and node[1] <= int(b) for a, b in found)
        held[pattern.startswith("!")] |= inner
    return held[False] and not held[True]


def file_slices(weights: list[int], text: str = TEXT) -> list[Slice]:
    """The slices of ``text``, whose member ``Long`` weighs ``weights``."""
    return [
        piece
        for a, b, weight in slices(text)
        for piece in inside(
            FILE, text, (a, b), weights if "Long(" in text[a : min(b, len(text))] else [weight]
        )
    ]


class CutInsideTests(unittest.TestCase):
    def cut(self, weights: list[int]) -> list[Slice]:
        return inside(FILE, TEXT, MEMBER, weights)

    def test_a_member_up_to_the_limit_stays_whole(self) -> None:
        self.assertEqual(self.cut([Cost(LONGEST)]), [Slice(FILE, *MEMBER, LONGEST)])

    def test_a_member_above_the_limit_has_a_piece_for_each_share_of_its_weight(self) -> None:
        for weight, pieces in ((LONGEST + 1, 3), (3 * PIECE, 3), (3 * PIECE + 1, 4)):
            with self.subTest(weight):
                member, *found = self.cut([Cost(weight)])

                self.assertEqual((member.start, member.end), MEMBER)
                self.assertEqual(member.pieces, tuple((p.start, p.end) for p in found))
                self.assertEqual(len(found), pieces)

    def test_without_the_time_of_each_piece_they_share_the_weight_evenly(self) -> None:
        member, *found = self.cut([Cost(3 * PIECE)])

        self.assertEqual([int(p.weight) for p in found], [PIECE] * 3)
        self.assertEqual(member.weight, 1)

    def test_the_rest_and_each_piece_weigh_the_times_given(self) -> None:
        found = self.cut([Cost(100), Cost(400), Cost(200), Cost(300)])

        self.assertEqual([int(p.weight) for p in found], [100, 400, 200, 300])

    def test_no_piece_touches_another_or_an_edge_of_the_member(self) -> None:
        member, *found = self.cut([Cost(5 * PIECE)])

        edges = [member.start, *(at for p in found for at in (p.start, p.end)), member.end]
        self.assertEqual(edges, sorted(set(edges)))
        self.assertEqual(len(found), 5)

    def test_a_member_of_the_suite_and_an_inert_one_are_not_cut(self) -> None:
        for kind in ("suite", "inert", "once"):
            with self.subTest(kind):
                self.assertEqual(len(self.cut([Cost(9 * PIECE, **{kind: True})])), 1)

    def test_a_member_with_too_few_blanks_is_not_cut(self) -> None:
        text = "class A { int F()=>G(1,2); }"

        found = inside(FILE, text, (9, 26), [Cost(2 * LONGEST)])

        self.assertEqual(found, [Slice(FILE, 9, 26, 2 * LONGEST)])

    def test_the_spans_count_utf16_units(self) -> None:
        wide = TEXT.replace("var total", "/* \U0001f600 */ var total")
        a, b = next((a, b) for a, b, _ in slices(wide) if "Long(" in wide[a:b])

        before = self.cut([Cost(3 * PIECE)])[-1]
        after = inside(FILE, wide, (a, b), [Cost(3 * PIECE)])[-1]

        self.assertEqual((after.start - before.start, after.end - before.end), (9, 9))


class PartsOfTheCutTests(unittest.TestCase):
    def test_every_node_of_the_member_is_in_exactly_one_part(self) -> None:
        every = file_slices([Cost(4 * PIECE)])
        ends = [token.end for token in tokens(TEXT) if MEMBER[0] <= token.end <= MEMBER[1]]
        starts = [at + len(TEXT[at:]) - len(TEXT[at:].lstrip()) for at in ends[:-1]]
        inner = sorted({*ends, *starts})

        for count in (1, 2, 3, len(every)):
            shares = [share(every, Part(n, count)) for n in range(1, count + 1)]
            for node in itertools.combinations(inner, 2):
                self.assertEqual(sum(holding(p, FILE, node) for p in shares), 1, (count, node))

    def test_the_part_of_the_member_excludes_only_the_pieces_of_other_parts(self) -> None:
        member, first, second, third = self.pieces()

        (found,) = [p for p in self.shares([member, first, second, third], 2) if p[1:]]

        self.assertEqual(found[0], f"{FILE}{{{member.start}..{member.end}}}")
        self.assertEqual(found[1], f"!{FILE}{{{first.start}..{first.end}}}")

    def test_a_member_with_all_its_pieces_is_one_span_with_nothing_excluded(self) -> None:
        member, *rest = self.pieces()

        self.assertEqual(
            share([member, *rest], Part(1, 1)), (f"{FILE}{{{member.start}..{member.end}}}",)
        )

    def pieces(self) -> list[Slice]:
        """The member and its pieces, the first of them as heavy as the others together."""
        return inside(FILE, TEXT, MEMBER, [Cost(10), Cost(500), Cost(250), Cost(240)])

    def shares(self, every: list[Slice], count: int) -> list[tuple[str, ...]]:
        return [share(every, Part(n, count)) for n in range(1, count + 1)]


class RepositoryCutTests(unittest.TestCase):
    """The proof of the 039 for the members of the repository that are cut inside."""

    def setUp(self) -> None:
        self.root = fakes.CI.parents[1]
        self.table = areas_doc.read_areas(self.root).areas
        area = next(a for a in self.table if a.prefix == "Core.Persistence.Content")
        core = mutation_core.whole(self.root, area, self.table)
        assert core is not None
        self.area, self.core = area, core
        self.every = mutation_core.pieces(self.root, core)
        self.long = [piece for piece in self.every if piece.pieces]

    def test_every_node_of_each_member_cut_is_in_exactly_one_part(self) -> None:
        shares = [share(self.every, Part(n, self.area.parts)) for n in range(1, 49)]
        self.assertGreater(len(self.long), 0)

        for member in self.long:
            named = [p for p in shares if any(member.file in pattern for pattern in p)]
            for node in itertools.combinations(self.points(member), 2):
                found = sum(holding(p, member.file, node) for p in named)
                self.assertEqual(found, 1, (member.file, node))

    def points(self, member: Slice) -> list[int]:
        """Where a node may start or end that tells one span from another: the edges of the member
        and of its pieces, and the character on each side of them."""
        edges = {member.start, member.end, *itertools.chain(*member.pieces)}
        near = {at + step for at in edges for step in (-1, 0, 1)}
        return sorted(at for at in near if member.start <= at <= member.end)

    def test_the_table_has_the_time_of_each_piece_of_every_member_cut(self) -> None:
        timed = [
            len(held)
            for seconds in measured_cost.MEASURED.values()
            for held in seconds.values()
            if isinstance(held, tuple)
        ]

        self.assertEqual(sorted(timed), sorted(len(member.pieces) + 1 for member in self.long))

    def test_no_member_of_another_area_is_cut_inside(self) -> None:
        for area in self.table:
            core = mutation_core.whole(self.root, area, self.table)
            if core is None or area.parts == 1 or area == self.area:
                continue
            cut = [p.file for p in mutation_core.pieces(self.root, core) if p.pieces]
            self.assertEqual(cut, [], area.prefix)


if __name__ == "__main__":
    unittest.main()
