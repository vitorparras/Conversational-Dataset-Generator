"""Judges the mutants of each critical module against the survivor ceiling of docs/operacao/017,
and the time each module took against its own ceiling; prints every survivor by place and change."""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import dataclass, replace
from time import monotonic

from ci.shared.areas_doc import Area

from .mutant import Mutant, MutantStatus
from .mutation_policy import MutationPolicy


@dataclass(frozen=True)
class Verdict:
    """What one part of the judgement prints: lines that fail the step and lines that inform."""

    failures: tuple[str, ...] = ()
    notes: tuple[str, ...] = ()


SECONDS_PER_MINUTE = 60
WHOLE = 100
#: Above these minutes a module is told of, without failing: on a slower machine of CI the same
#: mutants pass the ceiling.
NEAR = 17
SPLIT = "docs/operacao/039-repartir-a-mutacao.md"


@dataclass(frozen=True)
class ModuleResult:
    """The mutants of one module, what kept them from being read, how long the run took and whether
    it was one part of several."""

    area: Area
    mutants: tuple[Mutant, ...]
    problems: tuple[str, ...] = ()
    seconds: float = 0.0
    part: bool = False


@dataclass(frozen=True)
class LanguageRun:
    """One language's modules: those run, those with no code, and what failed or informs."""

    side: str
    results: tuple[ModuleResult, ...] = ()
    absent: tuple[Area, ...] = ()
    problems: tuple[str, ...] = ()
    notes: tuple[str, ...] = ()


@dataclass(frozen=True)
class Timed[T]:
    """What some work returned and the seconds it took."""

    value: T
    seconds: float


def timed[T](work: Callable[[], T]) -> Timed[T]:
    started = monotonic()
    value = work()
    return Timed(value, monotonic() - started)


def minutes(seconds: float) -> str:
    return f"{seconds / SECONDS_PER_MINUTE:.1f} min".replace(".", ",")


def over_ceiling(policy: MutationPolicy, seconds: float) -> bool:
    return seconds > policy.minutes * SECONDS_PER_MINUTE


def ceiling_problem(policy: MutationPolicy, prefix: str, seconds: float) -> str:
    """The finding of a ceiling passed: the module that passed it and the time spent."""
    return f"teto de {policy.minutes} min excedido em `{prefix}`: {minutes(seconds)} gastos"


def each[T](
    policy: MutationPolicy,
    targets: tuple[T, ...],
    mutate: Callable[[T, float], ModuleResult],
) -> tuple[tuple[ModuleResult, ...], tuple[str, ...]]:
    """Every target in turn, each with the whole ceiling to itself: the time is the module's, not
    shared with the others. The results, with the seconds each took, and the ceiling findings."""
    results: list[ModuleResult] = []
    for target in targets:
        measured = timed(lambda target=target: mutate(target, policy.minutes * SECONDS_PER_MINUTE))
        results.append(replace(measured.value, seconds=measured.seconds))
    findings = tuple(
        ceiling_problem(policy, result.area.prefix, result.seconds)
        for result in results
        if over_ceiling(policy, result.seconds)
    )
    return tuple(results), findings


def share(part: int, whole: int) -> str:
    return f"{WHOLE * part / whole if whole else 0.0:.1f} %".replace(".", ",")


def place(mutant: Mutant) -> str:
    return (
        f"{mutant.file}:{mutant.line}" if mutant.line else f"{mutant.file} (linha não localizada)"
    )


def outside(by: dict[MutantStatus, list[Mutant]]) -> list[str]:
    """The mutants left out of the share, so a switch-off in the code stays visible."""
    broken, ignored = len(by[MutantStatus.NOT_COUNTED]), len(by[MutantStatus.IGNORED])
    if not (broken or ignored):
        return []
    return [f"  fora da conta: {broken} não compilam, {ignored} ignorados ou desligados"]


def uncounted(result: ModuleResult) -> str | None:
    """Why a run where no mutant counts may pass: the report of a part must list some, all out of
    the share; None when it fails."""
    if result.part and result.mutants:
        return "nenhum mutante da parte entra na conta; o relatório lista os que ficaram fora"
    return None


def judge_module(result: ModuleResult, policy: MutationPolicy) -> Verdict:
    """Counts, survivors by place, and a failure above the ceiling, unchecked or empty, unless
    ``uncounted`` says why it may be empty."""
    by = {status: [m for m in result.mutants if m.status is status] for status in MutantStatus}
    killed, survived = by[MutantStatus.KILLED], by[MutantStatus.SURVIVED]
    generated = len(killed) + len(survived)
    name = f"{result.area.name} (`{result.area.prefix}`)"
    counts = f"{generated} gerados, {len(killed)} mortos, {len(survived)} sobreviventes"
    places = (f"  sobrevivente: {place(m)} — {m.change}" for m in survived)
    spent = f"  tempo: {minutes(result.seconds)} de {policy.minutes} min de teto"
    notes = (f"{name}: {counts} ({share(len(survived), generated)})", *places, *outside(by), spent)
    if result.seconds > NEAR * SECONDS_PER_MINUTE:
        near = f"{minutes(result.seconds)}, acima de {NEAR}; meça de novo como diz {SPLIT}"
        notes = (*notes, f"{name}: {near}")
    failures = [f"{name}: {problem}" for problem in result.problems]
    if by[MutantStatus.UNCHECKED]:
        failures.append(f"{name}: {len(by[MutantStatus.UNCHECKED])} mutantes não verificados")
    reason = uncounted(result)
    if generated == 0 and reason is None:
        failures.append(f"{name}: nenhum mutante gerado; o passo não passa vazio")
    if generated == 0 and reason is not None:
        notes = (*notes, f"{name}: {reason}")
    if len(survived) * WHOLE > policy.survivor_ceiling * generated:
        ceiling = f"passa do limite de {policy.survivor_ceiling} %"
        failures.append(f"{name}: {share(len(survived), generated)} de sobreviventes {ceiling}")
    return Verdict(tuple(failures), notes)


def judge_language(run: LanguageRun, policy: MutationPolicy) -> Verdict:
    """The verdicts of a language's modules, with its own problems and notes."""
    verdicts = [judge_module(result, policy) for result in run.results]
    absent = (
        f"{a.name} (`{a.prefix}`): sem código; a mutação vale quando houver" for a in run.absent
    )
    own = (f"{run.side}: {problem}" for problem in run.problems)
    failures = (*own, *(failure for verdict in verdicts for failure in verdict.failures))
    notes = (*run.notes, *(n for v in verdicts for n in v.notes), *absent)
    return Verdict(failures, notes)
