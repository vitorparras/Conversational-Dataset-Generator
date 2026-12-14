"""Runs mutation testing over exactly the critical modules of docs/operacao/areas, in both
languages.

The list of modules, the survivor ceiling and the time ceiling are read from the document on every
run; the configurations of Stryker.NET and of mutmut are generated from that list into the output
directory, so no scope lives in a tool's configuration file. With a module in the context only that
one runs, which is how CI gives each module a job and a ceiling of its own; without one, every
module runs in series, each with its own ceiling.
"""

from __future__ import annotations

from pathlib import Path

from ci.shared.areas_doc import FOLDER, Area, AreaTable, read_areas, within
from ci.shared.common import Context, StepResult, failed, passed, summarize

from . import mutation_core, mutation_service
from .mutation_judge import Verdict, judge_language
from .mutation_parts import SEPARATOR, Part, dealt, inert, module_name, parts_of, split_module
from .mutation_policy import critical, read_policy
from .mutation_scope import Round

NAME = "mutation"
#: The most jobs a matrix of GitHub takes; with one more, none of them runs.
MATRIX_LIMIT = 256
IDLE = "nenhuma fatia com código a mutar; a suíte não roda"


def listed(table: AreaTable) -> tuple[tuple[Area, ...], tuple[str, ...]]:
    """The critical modules of the area files, and what keeps the folder from giving them."""
    if table.problems:
        return (), table.problems
    modules = critical(table.areas)
    return modules, () if modules else (f"{FOLDER}: nenhuma área com Crítica `sim`",)


def jobs(root: Path, area: Area, areas: tuple[Area, ...]) -> tuple[str, ...]:
    """The names of the jobs of one module: its prefix, or one name per part when it has several."""
    count = mutation_core.part_count(root, area, areas)
    return tuple(module_name(area.prefix, part) for part in parts_of(count))


def idle(root: Path, area: Area, areas: tuple[Area, ...]) -> frozenset[Part]:
    """The parts of a core module whose slices hold no code Stryker could mutate, so they run no
    suite (#935). A whole module in one part always runs."""
    core_module = within(area.prefix, mutation_core.ROOT)
    core = mutation_core.whole(root, area, areas) if core_module else None
    if core is None:
        return frozenset()
    found = mutation_core.pieces(root, core)
    count = mutation_core.part_count(root, area, areas)
    held = ((part, dealt(found, part)) for part in parts_of(count) if part is not None)
    return frozenset(part for part, mine in held if inert(mine))


def names(root: Path) -> tuple[tuple[str, ...], tuple[str, ...]]:
    """The names CI hands to ``--module``, one job each, and the problems with the list."""
    table = read_areas(root)
    modules, problems = listed(table)
    found = tuple(name for area in modules for name in jobs(root, area, table.areas))
    if len(found) > MATRIX_LIMIT:
        over = f"{len(found)} jobs de mutação, e a matriz do GitHub aceita {MATRIX_LIMIT}"
        problems = (*problems, f"{FOLDER}: {over}; reduza as partes de uma área")
    return found, problems


def wrong_part(ctx: Context, area: Area, part: Part | None, once: Round) -> str | None:
    """Why the part asked for is not one of the parts the area runs in, or None when it is."""
    if part is None:
        return None
    count = mutation_core.part_count(ctx.root, area, once.areas)
    if part.holds(count):
        return None
    return f"`{area.prefix}` roda em {count} parte(s); `{SEPARATOR}{part.label}` não é uma delas"


def halted(ctx: Context, area: Area, part: Part | None, once: Round) -> StepResult | None:
    """How the run of one module ends before Stryker: refused for a part the area does not run in,
    passed for a part with no code to mutate; None when Stryker runs."""
    if wrong := wrong_part(ctx, area, part, once):
        return failed(NAME, wrong)
    if ctx.module and part in idle(ctx.root, area, once.areas):
        return passed(NAME, f"`{ctx.module}`: {IDLE}")
    return None


def run(ctx: Context) -> StepResult:
    policy = read_policy(ctx.root)
    if isinstance(policy, tuple):
        return failed(NAME, *policy)
    table = read_areas(ctx.root)
    every, problems = listed(table)
    if problems:
        return failed(NAME, *problems)
    asked, part, malformed = split_module(ctx.module)
    if malformed:
        return failed(NAME, malformed)
    modules = tuple(area for area in every if asked in (None, area.prefix))
    if not modules:
        known = ", ".join(f"`{area.prefix}`" for area in every)
        return failed(NAME, f"`{ctx.module}` não é módulo crítico de {FOLDER}; são: {known}")
    once = Round(table.areas, policy)
    if (stop := halted(ctx, modules[0], part, once)) is not None:
        return stop
    core = tuple(area for area in modules if within(area.prefix, mutation_core.ROOT))
    service = tuple(area for area in modules if within(area.prefix, mutation_service.ROOT))
    stray = (
        f"`{a.prefix}`: nenhuma ferramenta de mutação o alcança"
        for a in modules
        if a not in (*core, *service)
    )
    verdicts = (
        Verdict(tuple(stray)),
        judge_language(mutation_core.run_core(ctx, core, once), policy),
        judge_language(mutation_service.run_service(ctx, service, once), policy),
    )
    failures = tuple(line for verdict in verdicts for line in verdict.failures)
    notes = tuple(line for verdict in verdicts for line in verdict.notes)
    rule = f"{policy.survivor_ceiling} % de sobreviventes e {policy.minutes} min por módulo"
    which = f"módulo `{ctx.module}`" if ctx.module else f"{len(modules)} módulos críticos"
    header = f"{which} (coluna Crítica, {len(every)} no total); limite {rule}"
    lines = (header, *failures, *notes)
    summarize("\n".join(("### Mutação", "", *(f"- {line}" for line in lines), "")))
    return (failed if failures else passed)(NAME, *lines)
