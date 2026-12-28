"""Tests for the cut inside a member whose mutants take too long for one part (#1414): the member
keeps what crosses the edge of a piece, and each node Stryker may mutate is in exactly one part."""

from __future__ import annotations

import itertools
import re
import unittest

from ci.mutation import measured_cost, mutation_core
from ci.mutation.mutation_cost import Cost
from ci.mutation.mutation_inside import inside
from ci.mutation.mutation_members import slices
from ci.mutation.mutation_parts import Part, Slice, share
from ci.shared import areas_doc
from ci.shared.areas_doc import Area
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
#: The seconds a member of the table may take whole, as the 039 says.
LONGEST = 300
#: The same, for the area whose parts have the least room (0111).
LONGEST_OF = {"Core.Persistence.Content": 200}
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

    def test_a_member_with_only_its_own_weight_stays_whole(self) -> None:
        for weight in (Cost(10**6), Cost(9, suite=True)):
            with self.subTest(weight):
                (found,) = self.cut([weight])

                self.assertEqual(found, Slice(FILE, *MEMBER, weight))
                self.assertIs(found.weight, weight)

    def test_a_member_with_the_weight_of_each_piece_has_that_many(self) -> None:
        for pieces in (1, 3, 5):
            with self.subTest(pieces):
                member, *found = self.cut([Cost(7)] * (pieces + 1))

                self.assertEqual((member.start, member.end), MEMBER)
                self.assertEqual(member.pieces, tuple((p.start, p.end) for p in found))
                self.assertEqual(len(found), pieces)

    def test_the_rest_and_each_piece_weigh_the_times_given(self) -> None:
        found = self.cut([Cost(100), Cost(400), Cost(200), Cost(300)])

        self.assertEqual([int(p.weight) for p in found], [100, 400, 200, 300])

    def test_no_piece_touches_another_or_an_edge_of_the_member(self) -> None:
        member, *found = self.cut([Cost(7)] * 6)

        edges = [member.start, *(at for p in found for at in (p.start, p.end)), member.end]
        self.assertEqual(edges, sorted(set(edges)))
        self.assertEqual(len(found), 5)

    def test_a_member_with_too_few_blanks_is_not_cut(self) -> None:
        text = "class A { int F()=>G(1,2); }"

        found = inside(FILE, text, (9, 26), [Cost(7), Cost(8), Cost(9)])

        self.assertEqual(found, [Slice(FILE, 9, 26, 24)])

    def test_the_spans_count_utf16_units(self) -> None:
        wide = TEXT.replace("var total", "/* \U0001f600 */ var total")
        a, b = next((a, b) for a, b, _ in slices(wide) if "Long(" in wide[a:b])

        before = self.cut([Cost(7)] * 4)[-1]
        after = inside(FILE, wide, (a, b), [Cost(7)] * 4)[-1]

        self.assertEqual((after.start - before.start, after.end - before.end), (9, 9))


class PartsOfTheCutTests(unittest.TestCase):
    def test_every_node_of_the_member_is_in_exactly_one_part(self) -> None:
        every = file_slices([Cost(7)] * 5)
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
    """The proof of the 039 for the areas of the repository that the time cuts."""

    def setUp(self) -> None:
        self.root = fakes.CI.parents[1]
        self.table = areas_doc.read_areas(self.root).areas
        self.every = {a: self.pieces(a) for a in self.table if a.prefix in measured_cost.MEASURED}
        self.long = [p for every in self.every.values() for p in every if p.pieces]

    def pieces(self, area: Area) -> list[Slice]:
        core = mutation_core.whole(self.root, area, self.table)
        return [] if core is None else mutation_core.pieces(self.root, core)

    def test_every_node_of_each_member_is_in_exactly_one_part(self) -> None:
        self.assertEqual({a.prefix for a in self.every}, set(measured_cost.MEASURED))
        self.assertGreater(len(self.long), 0)

        for area, every in self.every.items():
            shares = [share(every, Part(n, area.parts)) for n in range(1, area.parts + 1)]
            for member in every:
                named = [p for p in shares if any(member.file in pattern for pattern in p)]
                for node in itertools.combinations(self.points(member), 2):
                    found = sum(holding(p, member.file, node) for p in named)
                    self.assertEqual(found, 1, (area.prefix, member.file, node))

    def points(self, member: Slice) -> list[int]:
        """Where a node may start or end that tells one span from another: the edges of the member
        and of its pieces, and the character on each side of them."""
        edges = {member.start, member.end, *itertools.chain(*member.pieces)}
        near = {at + step for at in edges for step in (-1, 0, 1)}
        return sorted(at for at in near if member.start <= at <= member.end)

    def test_the_table_cuts_every_member_above_the_longest_and_no_other(self) -> None:
        every: list[tuple[int, ...]] = []
        for area, files in measured_cost.MEASURED.items():
            longest = LONGEST_OF.get(area, LONGEST)
            held = [seconds for file in files.values() for seconds in file.values()]
            timed = [s for s in held if isinstance(s, tuple)]
            every += timed

            with self.subTest(area=area):
                self.assertEqual([s for s in held if isinstance(s, int) and s > longest], [])
                self.assertEqual([s for s in timed if sum(s) <= longest], [])

        self.assertEqual(
            sorted(map(len, every)), sorted(len(member.pieces) + 1 for member in self.long)
        )

    def test_no_member_of_another_area_is_cut_inside(self) -> None:
        for area in self.table:
            if area.parts > 1 and area not in self.every:
                cut = [piece.file for piece in self.pieces(area) if piece.pieces]
                self.assertEqual(cut, [], area.prefix)


if __name__ == "__main__":
    unittest.main()
