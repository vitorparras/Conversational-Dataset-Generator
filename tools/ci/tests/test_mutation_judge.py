"""Tests for the judgement of one module's mutants against the survivor ceiling."""

from __future__ import annotations

import unittest
from dataclasses import replace
from unittest import mock

from ci.mutation import mutation_judge
from ci.mutation.mutant import Mutant, MutantStatus
from ci.mutation.mutation_judge import LanguageRun, ModuleResult, judge_language, judge_module
from ci.mutation.mutation_policy import MutationPolicy
from ci.shared.areas_doc import Area

AREA = Area("Registro", "Core.Platform.Logging", 90)
POLICY = MutationPolicy(20, 20, "ConfigureAwait")
KILLED = Mutant("a.cs", 1, "", MutantStatus.KILLED)
SURVIVED = Mutant("a.cs", 7, "Equality mutation: `a != b`", MutantStatus.SURVIVED)
BROKEN = Mutant("a.cs", 3, "", MutantStatus.NOT_COUNTED)
IGNORED = Mutant("a.cs", 5, "", MutantStatus.IGNORED)
UNPLACED = Mutant("a.py", 0, "`a` → `b`", MutantStatus.SURVIVED)
TEXT = Area("Texto", "Core.Boundary.Text", 90)
CEILING_SECONDS = 20 * 60
UNCHECKED = Mutant("a.cs", 4, "", MutantStatus.UNCHECKED)


def module(killed: int, survived: int, *others: Mutant) -> ModuleResult:
    return ModuleResult(AREA, (KILLED,) * killed + (SURVIVED,) * survived + others)


class MutationJudgeTests(unittest.TestCase):
    def test_nineteen_percent_of_survivors_passes(self) -> None:
        verdict = judge_module(module(81, 19), POLICY)

        self.assertEqual(verdict.failures, ())

    def test_twenty_percent_of_survivors_passes(self) -> None:
        verdict = judge_module(module(80, 20), POLICY)

        self.assertEqual(verdict.failures, ())

    def test_twenty_one_percent_of_survivors_fails(self) -> None:
        verdict = judge_module(module(79, 21), POLICY)

        expected = "21,0 % de sobreviventes passa do limite de 20 %"
        self.assertEqual(verdict.failures, (f"Registro (`Core.Platform.Logging`): {expected}",))

    def test_the_ceiling_comes_from_the_policy(self) -> None:
        verdict = judge_module(module(81, 19), MutationPolicy(10, 20, "ConfigureAwait"))

        self.assertEqual(len(verdict.failures), 1)

    def test_mutants_that_never_counted_stay_out_of_the_share(self) -> None:
        verdict = judge_module(module(4, 1, BROKEN, IGNORED), POLICY)

        expected = "Registro (`Core.Platform.Logging`): 5 gerados, 4 mortos, 1 sobreviventes"
        self.assertEqual(verdict.notes[0], f"{expected} (20,0 %)")

    def test_each_survivor_is_listed_by_file_line_and_change(self) -> None:
        verdict = judge_module(module(4, 1), POLICY)

        self.assertEqual(verdict.notes[1], "  sobrevivente: a.cs:7 — Equality mutation: `a != b`")

    def test_a_part_over_seventeen_minutes_is_told_and_does_not_fail(self) -> None:
        part = replace(module(5, 0), area=replace(AREA, name="Registro, parte 2/3"), part=True)

        for seconds, told in ((17 * 60.0, False), (17 * 60.0 + 6, True)):
            with self.subTest(seconds=seconds):
                verdict = judge_module(replace(part, seconds=seconds), POLICY)

                expected = (
                    "Registro, parte 2/3 (`Core.Platform.Logging`): 17,1 min, acima de 17;"
                    " meça de novo como diz docs/operacao/039-repartir-a-mutacao.md"
                )
                self.assertEqual(verdict.failures, ())
                self.assertEqual(expected in verdict.notes, told)

    def test_an_unchecked_mutant_fails(self) -> None:
        verdict = judge_module(module(5, 0, UNCHECKED), POLICY)

        expected = "Registro (`Core.Platform.Logging`): 1 mutantes não verificados"
        self.assertEqual(verdict.failures, (expected,))

    def test_a_module_with_no_mutant_generated_fails(self) -> None:
        verdict = judge_module(module(0, 0, BROKEN), POLICY)

        expected = "nenhum mutante gerado; o passo não passa vazio"
        self.assertEqual(verdict.failures, (f"Registro (`Core.Platform.Logging`): {expected}",))

    def test_a_part_whose_mutants_are_all_out_of_the_share_passes_with_a_note(self) -> None:
        verdict = judge_module(replace(module(0, 0, BROKEN, IGNORED), part=True), POLICY)

        self.assertEqual(verdict.failures, ())
        self.assertIn("nenhum mutante da parte entra na conta", verdict.notes[-1])

    def test_a_part_whose_report_lists_no_mutant_fails(self) -> None:
        verdict = judge_module(replace(module(0, 0), part=True), POLICY)

        expected = "nenhum mutante gerado; o passo não passa vazio"
        self.assertEqual(verdict.failures, (f"Registro (`Core.Platform.Logging`): {expected}",))

    def test_mutants_out_of_the_share_are_counted_by_kind(self) -> None:
        verdict = judge_module(module(4, 0, BROKEN, IGNORED, IGNORED), POLICY)

        self.assertEqual(
            verdict.notes[1], "  fora da conta: 1 não compilam, 2 ignorados ou desligados"
        )

    def test_a_survivor_without_a_line_says_it_was_not_placed(self) -> None:
        verdict = judge_module(module(9, 0, UNPLACED), POLICY)

        self.assertEqual(
            verdict.notes[1], "  sobrevivente: a.py (linha não localizada) — `a` → `b`"
        )


class MutationCeilingRuleTests(unittest.TestCase):
    def test_time_exactly_at_the_ceiling_is_not_over_it(self) -> None:
        self.assertFalse(mutation_judge.over_ceiling(POLICY, CEILING_SECONDS))

    def test_one_second_past_the_ceiling_is_over_it(self) -> None:
        self.assertTrue(mutation_judge.over_ceiling(POLICY, CEILING_SECONDS + 1))

    def test_the_ceiling_minutes_come_from_the_policy(self) -> None:
        longer = MutationPolicy(20, 30, "ConfigureAwait")
        self.assertFalse(mutation_judge.over_ceiling(longer, CEILING_SECONDS + 1))

    def test_the_ceiling_finding_names_the_modules_and_the_time(self) -> None:
        found = mutation_judge.ceiling_problem(POLICY, "A.B", 1290.0)

        self.assertEqual(found, "teto de 20 min excedido em `A.B`: 21,5 min gastos")

    def test_timed_returns_the_value_and_the_seconds_between_two_readings(self) -> None:
        with mock.patch("ci.mutation.mutation_judge.monotonic", side_effect=[10.0, 70.0]):
            measured = mutation_judge.timed(lambda: "ZQX")

        self.assertEqual((measured.value, measured.seconds), ("ZQX", 60.0))

    def test_a_language_problem_fails_named_by_its_side(self) -> None:
        run = LanguageRun("núcleo", problems=("ZQX quebrou",))

        verdict = judge_language(run, POLICY)

        self.assertEqual(verdict.failures, ("núcleo: ZQX quebrou",))

    def test_a_module_without_code_is_a_note_not_a_failure(self) -> None:
        run = LanguageRun("núcleo", absent=(TEXT,))

        verdict = judge_language(run, POLICY)

        expected = "Texto (`Core.Boundary.Text`): sem código; a mutação vale quando houver"
        self.assertEqual((verdict.failures, verdict.notes), ((), (expected,)))

    def test_the_time_of_the_module_is_reported_against_the_ceiling(self) -> None:
        timed = replace(module(1, 0), seconds=75.0)

        verdict = judge_module(timed, POLICY)

        self.assertEqual(verdict.notes[-1], "  tempo: 1,2 min de 20 min de teto")

    def test_each_target_has_the_whole_ceiling_to_itself(self) -> None:
        cuts: list[float] = []

        def mutate(_target: str, seconds: float) -> ModuleResult:
            cuts.append(seconds)
            return module(1, 0)

        with mock.patch(
            "ci.mutation.mutation_judge.monotonic", side_effect=[0.0, 900.0, 0.0, 900.0]
        ):
            results, findings = mutation_judge.each(POLICY, ("a", "b"), mutate)

        self.assertEqual((cuts, findings), ([CEILING_SECONDS, CEILING_SECONDS], ()))
        self.assertEqual([r.seconds for r in results], [900.0, 900.0])

    def test_only_the_module_that_passed_its_ceiling_is_named(self) -> None:
        with mock.patch(
            "ci.mutation.mutation_judge.monotonic", side_effect=[0.0, 1300.0, 0.0, 60.0]
        ):
            _, findings = mutation_judge.each(
                POLICY, (TEXT, AREA), lambda area, _s: ModuleResult(area, (KILLED,))
            )

        self.assertEqual(
            findings, ("teto de 20 min excedido em `Core.Boundary.Text`: 21,7 min gastos",)
        )

    def test_module_failures_reach_the_language_verdict(self) -> None:
        run = LanguageRun("núcleo", (module(1, 1),))

        verdict = judge_language(run, POLICY)

        self.assertEqual(len(verdict.failures), 1)
