"""Tests for the cut of a C# file between the members of its types (#585): where a member ends, what
is never cut and the offsets Stryker counts the spans in."""

from __future__ import annotations

import unittest
from itertools import pairwise
from pathlib import Path

from ci.mutation import mutation_members
from ci.mutation.mutation_cost import SUITE_MUTANT, Cost
from ci.mutation.mutation_members import UNBOUNDED, member_ends, slices

from . import support

TYPE = """using System;

namespace Core.X;

/// <summary>Doc with { and ; and "quotes".</summary>
public sealed class Box
{
    private const string Sql = "SELECT '{' || ';'";
    private readonly int size;

    public Box(int size)
    {
        this.size = size;
    }

    [Obsolete("x")]
    public int Size => size;

    public int Twice() { return size * 2; }

    public static int Count { get; } = 3;
}
"""


def members(text: str) -> list[str]:
    """The text between one cut and the next, trimmed: what each member holds, to read the cuts."""
    bounds = (0, *member_ends(text))
    return [text[a:b].strip() for a, b in pairwise(bounds)]


class WhereMembersEndTests(unittest.TestCase):
    def test_a_cut_follows_each_field_constructor_property_and_method(self) -> None:
        found = members(TYPE)

        self.assertEqual(len(found), 6)
        self.assertTrue(found[0].endswith("""const string Sql = "SELECT '{' || ';'";"""))
        self.assertEqual(found[1], "private readonly int size;")
        self.assertTrue(found[2].startswith("public Box(int size)") and found[2].endswith("}"))
        self.assertTrue(found[3].startswith('[Obsolete("x")]') and found[3].endswith("size;"))
        self.assertEqual(found[4], "public int Twice() { return size * 2; }")
        self.assertEqual(found[5], "public static int Count { get; } = 3;")

    def test_the_braces_in_comments_strings_and_characters_are_not_read(self) -> None:
        text = 'class A { char a = \'{\'; string b = "}"; /* } */ string c = @"}""{"; // }\n}\n'

        self.assertEqual(members(text)[1], 'string b = "}";')

    def test_the_holes_of_an_interpolated_string_may_hold_strings_and_braces(self) -> None:
        text = 'class A { string a = $"{(x ? "}" : "{")} {{}}"; int b = 1; }\n'

        self.assertEqual(len(member_ends(text)), 2)

    def test_a_raw_string_hides_its_braces(self) -> None:
        text = 'class A { string a = """\n  { "x": ";" }\n  """; int b; }\n'

        self.assertEqual(len(member_ends(text)), 2)

    def test_a_lambda_with_a_body_does_not_end_the_member_that_holds_it(self) -> None:
        text = "class A { Task Run() => Task.Run(() => { Work(); }); int b; }\n"

        self.assertEqual(members(text)[1:], ["int b;"])
        self.assertTrue(members(text)[0].endswith("Task.Run(() => { Work(); });"))

    def test_the_initializer_after_the_accessors_stays_with_its_property(self) -> None:
        text = "class A { int P { get; } = 1; int Q { get; } }\n"

        self.assertEqual(members(text)[1], "int Q { get; }")
        self.assertTrue(members(text)[0].endswith("int P { get; } = 1;"))

    def test_a_nested_type_is_one_member_and_is_never_cut_inside(self) -> None:
        text = "class A { class B { int x; void M() { } } int y; }\n"

        self.assertEqual(len(member_ends(text)), 2)

    def test_a_constraint_that_says_class_does_not_make_a_method_a_type(self) -> None:
        text = "class A { void M<T>() where T : class { Work(); } int b; }\n"

        self.assertEqual(len(member_ends(text)), 2)

    def test_the_members_of_every_type_of_the_file_are_cut(self) -> None:
        text = "namespace N { class A { int a; } class B { int b; } }\n"

        self.assertEqual(len(member_ends(text)), 2)

    def test_a_file_whose_braces_do_not_close_is_never_cut(self) -> None:
        self.assertEqual(member_ends("class A { int a; void M() { }\n"), ())
        self.assertEqual(member_ends("class A { int a; } }\n"), ())

    def test_an_enum_and_a_file_without_types_are_never_cut(self) -> None:
        self.assertEqual(member_ends("enum E { A, B, C }\n"), ())
        self.assertEqual(member_ends("using System;\nConsole.WriteLine(1);\n"), ())


class SlicesTests(unittest.TestCase):
    def test_the_slices_follow_one_another_from_the_first_character_to_the_unbounded_end(
        self,
    ) -> None:
        found = slices(TYPE)

        self.assertEqual((found[0][0], found[-1][1]), (0, UNBOUNDED))
        self.assertTrue(all(a[1] == b[0] for a, b in pairwise(found)))
        self.assertTrue(all(start < end for start, end, _ in found))

    def test_a_file_without_cuts_is_one_slice_of_the_whole_file(self) -> None:
        found = slices("enum E { A }\n")

        self.assertEqual((len(found), found[0][:2]), (1, (0, UNBOUNDED)))

    def test_the_weight_of_a_slice_is_its_tokens_so_documentation_weighs_nothing(self) -> None:
        body = "int a; int Big() { return 1 + 2 + 3 + 4; } }\n"
        plain = "class A { " + body
        documented = "class A { /// " + "word " * 50 + "\n " + body

        weights = [w for _, _, w in slices(plain)]

        self.assertEqual([w for _, _, w in slices(documented)], weights)
        self.assertGreater(weights[1], weights[0])

    def test_the_offsets_count_utf16_units_and_every_character_of_the_line_break(self) -> None:
        text = 'class A { string a = "😀";\r\n int b; }\r\n'

        first_end = slices(text)[0][1]

        self.assertEqual(
            text.encode("utf-16-le")[: first_end * 2].decode("utf-16-le"),
            'class A { string a = "😀";',
        )
        self.assertEqual(first_end, len(text.split("\r\n", maxsplit=1)[0]) + 1)

    def test_each_slice_starts_where_the_member_before_ended(self) -> None:
        pieces = [TYPE[a : min(b, len(TYPE))] for a, b, _ in slices(TYPE)]

        self.assertEqual("".join(pieces), TYPE)
        self.assertEqual(len(pieces), len(member_ends(TYPE)) + 1)

    def test_the_largest_offset_is_the_one_of_a_pattern_without_a_span(self) -> None:
        self.assertEqual(mutation_members.UNBOUNDED, 2147483647)


LIST = """class A
{
    public int Before;

    public static IReadOnlyList<C> All { get; } =
    [
        new(One, "a", K.X),
        new(One, "b", K.Y),
        new(Two, "c", K.Z),
    ];

    public int After() { return 1; }
}
"""


def cut(text: str) -> list[str]:
    """What each slice holds, in order, to read the cuts."""
    return [text[a : min(b, len(text))] for a, b, _ in slices(text)]


def weight_of(member: str) -> int:
    """The weight of the slice of ``member``, put after a plain field in a class."""
    return slices("class A { int first; " + member + " }")[1][2]


class WeightTests(unittest.TestCase):
    """What Stryker tests against the whole suite weighs a mutant of the suite for each literal it
    mutates; the rest weighs its tokens (#683, #849)."""

    def test_each_literal_of_a_static_initializer_weighs_a_mutant_of_the_suite(self) -> None:
        field = weight_of('static readonly string F = "x";')
        property_ = weight_of("static bool P { get; } = true;")
        two = weight_of('static readonly string F = $"a{b}" + @"c";')

        self.assertEqual(field, weight_of('readonly string F = "x";') + 1 + SUITE_MUTANT)
        self.assertEqual(property_, weight_of("bool P { get; } = true;") + 1 + SUITE_MUTANT)
        self.assertEqual(
            two, weight_of('readonly string F = $"a{b}" + @"c";') + 1 + 2 * SUITE_MUTANT
        )

    def test_a_static_initializer_without_a_literal_weighs_its_tokens(self) -> None:
        self.assertEqual(
            weight_of("static int P { get; } = 1;"), weight_of("int P { get; } = 1;") + 1
        )
        self.assertEqual(
            weight_of("static readonly char C = 'x'; /* \"y\" */"),
            weight_of("readonly char C = 'x';") + 1,
        )

    def test_arithmetic_and_the_initializer_of_a_static_array_weigh_a_mutant_each(self) -> None:
        self.assertEqual(
            weight_of("static readonly int[] X = { 1 + 2 };"),
            weight_of("readonly int[] X = { 1 + 2 };") + 1 + 2 * SUITE_MUTANT,
        )

    def test_each_operator_or_initializer_stryker_mutates_in_a_static_weighs_a_mutant(self) -> None:
        for value, mutants in (
            ("A - B * C / D % E", 4),
            ("-1", 1),
            ("A && B || C", 2),
            ("A == B", 1),
            ("A != B", 1),
            ("A ?? B", 1),
            ("new int[] { 1 }", 1),
            ("new Dictionary<K, V>(C) { [K.A] = V.A }", 1),
            ('"a" + Name + "b"', 2),
            ("new[] { 1 }", 0),
            ("new int[] { }", 0),
            ("new() { A = B }", 0),
            ("x => x", 0),
        ):
            static = weight_of(f"static readonly T F = {value};")
            plain = weight_of(f"readonly T F = {value};")

            self.assertEqual(static, plain + 1 + mutants * SUITE_MUTANT, value)

    def test_a_static_method_that_returns_a_list_of_tuples_is_not_an_initializer(self) -> None:
        method = "List<(int A, int B)> M() { return [-1]; }"

        self.assertEqual(weight_of(f"static {method}"), weight_of(method) + 1)

    def test_a_static_operator_is_not_an_initializer(self) -> None:
        operator = "bool operator <=(A a, A b) => a.N == b.N;"

        self.assertEqual(weight_of(f"static {operator}"), weight_of(operator) + 1)

    def test_a_static_field_of_tuples_is_an_initializer(self) -> None:
        for kind in ("Dictionary<K, (string A, string B)>", "List<(string A, string B)>"):
            field = f'readonly {kind} F = Of("a", "b");'

            self.assertEqual(
                weight_of(f"static {field}"), weight_of(field) + 1 + 2 * SUITE_MUTANT, kind
            )

    def test_a_literal_outside_a_static_initializer_weighs_no_mutant_of_the_suite(self) -> None:
        self.assertEqual(weight_of('readonly string F = "x";'), 5)
        self.assertEqual(weight_of('static string M() { return "x"; }'), 9)

    def test_a_static_constructor_weighs_its_literals_and_a_static_method_does_not(self) -> None:
        self.assertEqual(
            weight_of('static A() { Init("x"); }'),
            weight_of('A() { Init("x"); }') + 1 + SUITE_MUTANT,
        )
        self.assertEqual(
            weight_of("static int M() { return 1; }"), weight_of("int M() { return 1; }") + 1
        )

    def test_a_static_without_an_initializer_or_with_the_equals_in_parentheses_is_plain(
        self,
    ) -> None:
        self.assertEqual(
            weight_of("static int P { get; set; }"), weight_of("int P { get; set; }") + 1
        )
        self.assertEqual(
            weight_of("static void M(int a = 1) { }"), weight_of("void M(int a = 1) { }") + 1
        )

    def test_a_const_and_an_expression_body_are_plain(self) -> None:
        self.assertEqual(weight_of("const int C = 1;"), weight_of("int C = 1;") + 1)
        self.assertEqual(weight_of("static int P => 1;"), weight_of("int P => 1;") + 1)

    def test_the_first_member_of_a_type_weighs_as_any_other_static_initializer(self) -> None:
        field = 'static readonly string F = "x";'
        bare = 'namespace N; [Tag("t")] class A { ' + field + " int last; }"
        block = "namespace N { class A { " + field + " int last; } }"
        second = "class A { int only; } class B { " + field + " int last; }"

        for text, index in ((bare, 0), (block, 0), (second, 1)):
            weight = slices(text)[index][2]
            assert isinstance(weight, Cost)
            self.assertTrue(weight.suite, text)
            self.assertEqual(weight // SUITE_MUTANT, 1, text)

    def test_a_named_method_that_is_the_first_member_of_a_type_is_of_the_suite(self) -> None:
        weight = slices("class A { Task M(int a) { Run(a); } int last; }", frozenset({"M(int a)"}))

        assert isinstance(weight[0][2], Cost)
        self.assertTrue(weight[0][2].suite)

    def test_a_list_in_the_first_member_of_a_type_is_cut_between_its_elements(self) -> None:
        found = cut("class A { static C[] P = [new(), new()]; int last; }")

        self.assertEqual(found[:2], ["class A { static C[] P = [new(),", " new()];"])

    def test_a_using_static_does_not_make_the_next_member_static(self) -> None:
        text = "using static System.Math;\nclass A { int first; int b = 1; }\n"

        self.assertEqual([w for _, _, w in slices(text)][1], 4)

    def test_a_static_inside_a_body_does_not_make_the_member_static(self) -> None:
        self.assertEqual(
            weight_of("int M() { static int Local() => 1; var x = 2; return Local(); }"),
            weight_of("int M() { int Local() => 1; var x = 2; return Local(); }") + 1,
        )


SUITE = frozenset({"OpenAsync(int a, int b)"})


class SuiteWideTests(unittest.TestCase):
    """A member every test runs through weighs the factor, as Stryker tests each of its mutants
    against the whole suite; it is named by its signature, since nothing in the text says so
    (#849)."""

    def test_a_named_method_weighs_the_factor_times_its_tokens_and_another_does_not(self) -> None:
        text = (
            "class A { int first; Task OpenAsync(int a, int b) { Run(a); }"
            " Task Other(int a, int b) { Run(a); } }"
        )

        named = [w for _, _, w in slices(text, SUITE)]
        plain = [w for _, _, w in slices(text)]

        self.assertEqual(named[1], SUITE_MUTANT * plain[1])
        self.assertEqual(named[2], plain[2])

    def test_an_overload_with_other_parameters_does_not_weigh_the_factor(self) -> None:
        text = (
            "class A { int first; Task OpenAsync(int a) => OpenAsync(a, 1);"
            " Task OpenAsync(int a, int b) { Run(a); } }"
        )

        named = [w for _, _, w in slices(text, SUITE)]
        plain = [w for _, _, w in slices(text)]

        self.assertEqual(named[1:3], [plain[1], SUITE_MUTANT * plain[2]])

    def test_a_call_or_an_initializer_that_names_it_does_not_weigh_the_factor(self) -> None:
        text = (
            "class A { int first; Task M() { return OpenAsync(int a, int b); }"
            " Task F = OpenAsync(int a, int b); int P => OpenAsync(int a, int b); }"
        )

        named = [w for _, _, w in slices(text, SUITE)]

        self.assertEqual(named, [w for _, _, w in slices(text)])


def cost_of(member: str, suite: frozenset[str] = frozenset()) -> Cost:
    """The cost of the slice of ``member``, put after a plain field in a class."""
    found = slices("class A { int first; " + member + " }", suite)[1][2]
    assert isinstance(found, Cost)
    return found


class KindTests(unittest.TestCase):
    """A slice says whether Stryker tests its mutants against the whole suite, and whether it holds
    no code Stryker could mutate (#935)."""

    def test_a_field_an_event_and_a_property_without_a_body_are_inert(self) -> None:
        members = ("int f;", "event Handler E;", "int P { get; init; }", "C this[int i] { get; }")

        self.assertEqual([cost_of(m).inert for m in members], [True] * len(members))

    def test_the_head_of_a_file_up_to_its_first_field_is_inert(self) -> None:
        head = slices("using System;\nnamespace N;\nclass A { int first; int b; }")[0][2]

        self.assertTrue(isinstance(head, Cost) and head.inert)

    def test_a_record_of_only_its_parameters_is_inert(self) -> None:
        found = slices("namespace N;\n\npublic sealed record R(int A, IReadOnlyList<string> B);")

        self.assertTrue(all(isinstance(w, Cost) and w.inert for _, _, w in found))

    def test_a_record_with_a_default_a_base_call_or_a_body_is_not_inert(self) -> None:
        for text in (
            "record R(int A = 1);",
            "record R(int A) : Base(A);",
            "record R(int A) { int P => A; }",
        ):
            found = slices(text)[0][2]

            self.assertTrue(isinstance(found, Cost) and not found.inert, text)

    def test_whatever_may_hold_code_is_not_inert(self) -> None:
        members = (
            "void M() { }",
            "int P => f;",
            "int f = 0;",
            "int P { get { return f; } }",
            "event Handler E { add { } remove { } }",
            "[Flag(Kind.X)] int f;",
        )

        self.assertEqual([cost_of(m).inert for m in members], [False] * len(members))

    def test_a_statement_without_a_parenthesis_or_an_equals_is_not_inert(self) -> None:
        for text in ("return f;", "f++;", "--f;", "await f;", "throw f;"):
            found = slices(text)[0][2]

            self.assertTrue(isinstance(found, Cost) and not found.inert, text)

    def test_every_element_of_a_static_list_is_of_the_suite_and_none_is_inert(self) -> None:
        costs = [w for _, _, w in slices(LIST)][1:4]

        self.assertTrue(all(isinstance(c, Cost) and c.suite and not c.inert for c in costs))

    def test_a_static_initializer_and_a_named_method_are_of_the_suite(self) -> None:
        self.assertTrue(cost_of("static int P { get; } = 1;").suite)
        self.assertTrue(cost_of("Task OpenAsync(int a, int b) { Run(a); }", SUITE).suite)

    def test_a_static_method_and_a_plain_member_are_not_of_the_suite(self) -> None:
        members = ("static int M() { return 1; }", "int f = 1;", "Task Other(int a) { Run(a); }")

        self.assertEqual([cost_of(m, SUITE).suite for m in members], [False] * len(members))


class ListCutTests(unittest.TestCase):
    """A long list that initializes a static member is cut between its elements (#683)."""

    def test_the_elements_of_a_static_list_are_cut_after_each_comma_but_the_last(self) -> None:
        found = [piece.strip() for piece in cut(LIST)]

        self.assertEqual(len(found), 6)
        self.assertTrue(found[1].endswith('new(One, "a", K.X),'))
        self.assertTrue(found[1].startswith("public static IReadOnlyList<C> All { get; } ="))
        self.assertEqual(found[2], 'new(One, "b", K.Y),')
        self.assertTrue(found[3].startswith('new(Two, "c", K.Z),') and found[3].endswith("];"))
        self.assertTrue(found[4].startswith("public int After()"))
        self.assertEqual(found[5], "}")

    def test_the_slices_of_a_static_list_tile_the_file_and_end_after_a_comma_a_semicolon_or_a_brace(
        self,
    ) -> None:
        found = slices(LIST)

        self.assertEqual("".join(cut(LIST)), LIST)
        self.assertEqual((found[0][0], found[-1][1]), (0, UNBOUNDED))
        self.assertTrue(all(a[1] == b[0] for a, b in pairwise(found)))
        self.assertTrue(all(LIST[end - 1] in ",;}" for _, end, _ in found[:-1]))

    def test_every_slice_of_the_list_weighs_its_literal_and_the_next_member_does_not(self) -> None:
        weights = [w for _, _, w in slices(LIST)]

        self.assertTrue(all(SUITE_MUTANT < w < 2 * SUITE_MUTANT for w in weights[1:4]))
        self.assertEqual(weights[4], weight_of("int After() { return 1; }") + 1)

    def test_a_list_that_is_not_static_is_not_cut(self) -> None:
        self.assertEqual(len(slices(LIST.replace("static ", ""))), 4)

    def test_a_list_with_a_less_than_or_a_greater_than_in_it_is_not_cut(self) -> None:
        generic = LIST.replace('new(One, "a", K.X)', "new Dictionary<string, int>()")
        lambda_ = LIST.replace('new(One, "a", K.X)', "Make(x => x)")

        self.assertEqual(len(slices(generic)), 4)
        self.assertEqual(len(slices(lambda_)), 4)

    def test_the_brackets_of_an_array_type_or_an_attribute_do_not_start_a_list(self) -> None:
        array = "class A { int first; static int[] P = new int[] { 1, 2, 3 }; static int[] Q; }"
        attribute = 'class A { int first; [Obsolete("a", true)] static int P = 1; }'

        self.assertEqual(len(slices(array)), 4)
        self.assertEqual(len(slices(attribute)), 3)

    def test_a_trailing_comma_before_the_bracket_makes_no_empty_slice(self) -> None:
        text = "class A { int first; static int[] P = [1, 2,]; }"

        found = [piece.strip() for piece in cut(text)]

        self.assertEqual(found[1:], ["static int[] P = [1,", "2,];", "}"])

    def test_a_file_that_does_not_close_is_not_cut_inside_its_list(self) -> None:
        self.assertEqual(len(slices("class A { int first; static int[] P = [1, 2,")), 1)


class RealCodeTests(unittest.TestCase):
    """The cut over every file of core/src, which the step reads as it is."""

    SOURCES = support.VERIFY_CODE.parents[1] / "core/src"

    def files(self) -> list[tuple[Path, str]]:
        found = (p for p in self.SOURCES.rglob("*.cs") if not {"bin", "obj"} & set(p.parts))
        return [(p, p.read_bytes().decode("utf-8-sig")) for p in found]

    def test_the_slices_of_every_file_follow_one_another_and_end_at_a_member(self) -> None:
        for path, text in self.files():
            found = slices(text)

            self.assertEqual((found[0][0], found[-1][1]), (0, UNBOUNDED), path.name)
            self.assertTrue(all(a[1] == b[0] for a, b in pairwise(found)), path.name)
            for end in member_ends(text):
                self.assertIn(text[end - 1], "};", path.name)

    def test_a_cut_inside_a_member_of_the_real_code_is_only_after_a_comma_of_a_static_list(
        self,
    ) -> None:
        inside = 0
        for _, text in self.files():
            members = {len(text[:end].encode("utf-16-le")) // 2 for end in member_ends(text)}
            for _, end, _ in slices(text)[:-1]:
                if end not in members:
                    inside += 1
                    self.assertEqual(text.encode("utf-16-le")[end * 2 - 2 : end * 2], b",\x00")
        self.assertGreater(inside, 0)

    def test_the_braces_of_every_file_close_so_none_is_left_whole_by_a_misreading(self) -> None:
        cut = [path.name for path, text in self.files() if len(slices(text)) > 1]

        self.assertGreater(len(cut), len(self.files()) // 2)
