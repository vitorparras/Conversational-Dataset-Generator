"""Usage: mutation_issue.py <reports folder> <run url> <jobs of the matrix, as JSON>. Opens, or
comments on, the issue of each module the nightly mutation of main failed (decisão 0059): from each
job's `modulo.txt` and `relatorio.txt`, skipping the job that left `passou`; a job of the matrix
with no report files its module too, as long as some job left one. The issue takes the label and
the milestone of the phase the area file of the module declares, or the one of the maintenance,
which the next night trades for the one of the phase once there is one."""

from __future__ import annotations

import json
import re
import sys
from collections import defaultdict
from pathlib import Path
from typing import Any

ROOT = Path(__file__).resolve().parents[2]
sys.path.append(str(ROOT / "tools"))

from ci.mutation.mutation_parts import split_module  # noqa: E402
from ci.shared.areas_doc import read_areas  # noqa: E402
from ci.shared.common import RunCommand, run_process  # noqa: E402

PHASE = re.compile(r"fase[- ]0?(\d+)\b", re.IGNORECASE)
MAINTENANCE = "Manutenção (fora das fases)"
TITLE = "Mutação noturna reprovou em `{}`"
SURVIVOR = "sobrevivente:"
UNREPORTED = "sem relatório"
PASSED = "passou"
MISSING = "nenhum relatório deste job chegou; veja o run"
ARGUMENTS = 3
SHOWN_LINES = 60
NONE_LISTED = "- nenhum sobrevivente listado; veja a saída abaixo, se houver, e o run"


def reports(folder: Path, matrix: list[str]) -> dict[str, list[tuple[str, list[str]]]]:
    """The failing jobs by module: the name of each job and the lines its step printed, or
    ``MISSING`` for a job of ``matrix`` with no report when another job left one."""
    found: dict[str, list[tuple[str, list[str]]]] = defaultdict(list)
    reported: set[str] = set()
    for module_file in sorted(folder.glob("*/modulo.txt")):
        job = module_file.read_text(encoding="utf-8").strip()
        reported.add(job)
        if module_file.with_name(PASSED).is_file():
            continue
        report = module_file.with_name("relatorio.txt")
        lines = report.read_text(encoding="utf-8").splitlines() if report.is_file() else []
        found[split_module(job)[0] or job].append((job, lines))
    missing = [job for job in matrix if job not in reported] if reported else []
    for job in missing:
        found[split_module(job)[0] or job].append((job, [MISSING]))
    return found


def body(run: str, prefix: str, jobs: list[tuple[str, list[str]]]) -> str:
    """The text of the issue or comment: the module, the run, the survivors and the output."""
    survivors = [line.strip() for _, lines in jobs for line in lines if SURVIVOR in line]
    listed = [f"- {line}" for line in survivors] or [NONE_LISTED]
    output = (f"{job}:\n" + "\n".join(lines[:SHOWN_LINES]) for job, lines in jobs)
    head = [f"Módulo: `{prefix}`", f"Run: {run}", f"Jobs: {', '.join(job for job, _ in jobs)}"]
    return "\n".join((*head, "", "Mutantes sobreviventes:", *listed, "", "```", *output, "```", ""))


def open_issue(title: str, folder: Path, run: RunCommand) -> dict[str, Any] | str | None:
    """The open issue titled exactly ``title``, None, or why GitHub cannot say."""
    asked = ["gh", "issue", "list", "--state", "open", "--json", "number,title,labels,milestone"]
    outcome = run([*asked, "--limit", "1000"], folder)
    if not outcome.ok:
        return f"o gh não listou as issues abertas: {outcome.text.strip()}"
    issues = json.loads(outcome.text or "[]")
    return next((issue for issue in issues if issue["title"] == title), None)


def milestone_of(phase: int | None, folder: Path, run: RunCommand) -> str | None:
    """The title of the open milestone of the phase; the maintenance when there is none; None when
    the maintenance is not open either, or GitHub cannot say, as `gh` refuses a closed one's title
    and the next night gives the milestone the issue lacks."""
    outcome = run(["gh", "api", "repos/{owner}/{repo}/milestones?per_page=100"], folder)
    if not outcome.ok:
        return None
    titles = [item["title"] for item in json.loads(outcome.text or "[]")]
    wanted = (f"Fase {phase} ", MAINTENANCE)
    return next((title for start in wanted for title in titles if title.startswith(start)), None)


def lacking(prefix: str, issue: dict[str, Any], folder: Path, run: RunCommand) -> list[str]:
    """The options that give ``issue``, empty when new, the label and the milestone it lacks; what
    it already has, the label first, says the phase, and the area file only when it has neither. The
    milestone of the maintenance says none, and gives way to the one of the phase."""
    held = [label["name"] for label in issue.get("labels", []) if PHASE.match(label["name"])]
    milestone = issue["milestone"]["title"] if issue.get("milestone") else None
    known = PHASE.match(held[0] if held else milestone or "")
    settled = milestone not in {None, MAINTENANCE}
    areas = () if settled else read_areas(ROOT).areas
    declared = next((area.phase for area in areas if area.prefix == prefix), None)
    phase = int(known[1]) if known else declared
    flag = "--add-label" if issue else "--label"
    label = [] if held or phase is None else [flag, f"fase-{phase:02}"]
    wanted = milestone if settled else milestone_of(phase, folder, run)
    return [*label, *(["--milestone", wanted] if wanted and wanted != milestone else [])]


def file(prefix: str, text: str, folder: Path, run: RunCommand) -> str | None:
    """Comments on the open issue of the module or opens one, with the phase of the module; the
    reason when GitHub refused any of it."""
    title = TITLE.format(prefix)
    found = open_issue(title, folder, run)
    if isinstance(found, str):
        return found
    written = folder / f"corpo-{prefix}.md"
    written.write_text(text, encoding="utf-8")
    links = lacking(prefix, found or {}, folder, run)
    if found is None:
        commands = [["create", "--title", title, *links, "--body-file", str(written)]]
    else:
        number = str(found["number"])
        edit = [["edit", number, *links]] if links else []
        commands = [["comment", number, "--body-file", str(written)], *edit]
    outcomes = [run(["gh", "issue", *command], folder) for command in commands]
    refused = [outcome.text.strip() for outcome in outcomes if not outcome.ok]
    return f"`{prefix}`: o gh recusou: {'; '.join(refused)}" if refused else None


def main(argv: list[str], run: RunCommand = run_process) -> int:
    """Files each failing module, or the run when no report came; 1 then or on any refusal."""
    if len(argv) != ARGUMENTS:
        print(__doc__)
        return 2
    folder, url, matrix = Path(argv[0]), argv[1], json.loads(argv[2] or "[]")
    folder.mkdir(parents=True, exist_ok=True)
    found = reports(folder, matrix) or {UNREPORTED: [("sem reprovação relatada; veja o run", [])]}
    problems = [
        problem
        for prefix, jobs in found.items()
        if (problem := file(prefix, body(url, prefix, jobs), folder, run))
    ]
    print("\n".join(problems or ["mutação noturna: issues registradas"]))
    return 1 if problems or UNREPORTED in found else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
