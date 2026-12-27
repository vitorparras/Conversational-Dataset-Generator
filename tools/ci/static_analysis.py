#!/usr/bin/env python3
"""The repository's own semgrep rules over the core, the service and the tools, offline:
`python tools/ci/static_analysis.py` from the root, with the semgrep pinned in REQUIREMENTS.

`semgrep --test` first proves every rule against its marked examples, so a rule removed, broken or
narrowed fails; then an open finding, a part with no file analyzed or an unreadable file fails,
and so do more unparsed lines of core/src than the declared ceiling. A finding that is not a
defect is dispensed where it stands by `nosemgrep: <rule> <reason>`, never in core/src.
"""

from __future__ import annotations

import json
import os
import re
import subprocess
import sys
import tempfile
from collections.abc import Callable, Sequence
from dataclasses import dataclass
from pathlib import Path
from typing import Any, NamedTuple, cast

TOOL = "semgrep"
SELF = "tools/ci/static_analysis.py"
REQUIREMENTS = "tools/ci/static-analysis-requirements.txt"
RULES = "tools/ci/semgrep"
EXAMPLES = "tools/ci/tests/semgrep"
PARTS = {"core": ".cs", "language-service": ".py", "tools": ".py"}
FAMILIES = ("secret-literal", "sql-concatenation", "path-from-input", "weak-crypto")
REQUIRED_RULES = tuple(f"{family}-{lang}" for family in FAMILIES for lang in ("python", "csharp"))
QUIET = ("--metrics=off", "--disable-version-check", "--quiet")
RULE_TESTS = f"{TOOL} --test --config {RULES} {EXAMPLES}"
# Lines of core/src the C# parser of the pinned semgrep cannot read: the declaration lines of
# C# 12 primary constructors (the body is analysed). Only a class that takes a logger has one, since
# S1312 refuses a logger field, or one that takes more parameters than a method may (SignIn).
# Raise it only with the reason in the pull request; lower it when the code or semgrep allows.
UNPARSED_CORE_SRC_LINES = 10
FORBIDDEN_FOLDER = "core/src/"
MIN_REASON_WORDS = 3
PARTIAL = "PartialParsing"
TAIL_LINES = 20
DISPENSING = "não sendo defeito: `nosemgrep: <regra> <motivo>` na linha ou acima, fora de core/src"
COMMENT = re.compile(
    r"(?:#|//)\s*nosemgrep(?::\s*(?P<rules>[\w.-]+(?:\s*,\s*[\w.-]+)*))?(?P<reason>.*)"
)


class Outcome(NamedTuple):
    ok: bool
    text: str


Run = Callable[[Sequence[str], Path], Outcome]


@dataclass(frozen=True)
class Result:
    ok: bool
    details: tuple[str, ...]


@dataclass(frozen=True)
class Finding:
    """A match: the rule id without the prefix semgrep adds, the file and the match's first line."""

    rule: str
    path: str
    line: int


def run_process(command: Sequence[str], cwd: Path) -> Outcome:
    """Runs semgrep in UTF-8: on Windows it writes the report in the system code page."""
    done = subprocess.run(
        list(command),
        cwd=cwd,
        env={**os.environ, "PYTHONUTF8": "1"},
        capture_output=True,
        text=True,
        encoding="utf-8",
        errors="replace",
        check=False,
    )
    return Outcome(done.returncode == 0, done.stdout + done.stderr)


def tail(text: str) -> list[str]:
    return text.splitlines()[-TAIL_LINES:]


def parse(text: str) -> dict[str, Any] | None:
    """The JSON object in ``text``, or None when there is none."""
    try:
        data = json.loads(text)
    except json.JSONDecodeError:
        return None
    return cast("dict[str, Any]", data) if isinstance(data, dict) else None


def read(report: Path) -> dict[str, Any] | None:
    """The scan report, or None when it is missing, malformed or lacks results and paths."""
    data = parse(report.read_text(encoding="utf-8")) if report.is_file() else None
    return data if data is not None and {"results", "paths"} <= data.keys() else None


def items(container: dict[str, Any], key: str) -> list[dict[str, Any]]:
    return cast("list[dict[str, Any]]", container.get(key) or [])


def slashed(path: object) -> str:
    """The path as this step compares it: semgrep on Windows reports it with backslashes."""
    return str(path or "").replace("\\", "/")


def scanned(report: dict[str, Any]) -> tuple[str, ...]:
    paths = cast("dict[str, Any]", report.get("paths") or {})
    return tuple(slashed(path) for path in cast("list[str]", paths.get("scanned") or []))


def findings(report: dict[str, Any]) -> tuple[Finding, ...]:
    """Every match, with the rule id stripped of the folder prefix semgrep puts before it."""
    return tuple(
        Finding(str(r["check_id"]).rsplit(".", 1)[-1], slashed(r["path"]), int(r["start"]["line"]))
        for r in items(report, "results")
    )


def kind_of(error: dict[str, Any]) -> str:
    """The error kind: a plain name, or the first item of a kind that carries spans."""
    kind = cast("object", error.get("type"))
    return str(cast("list[object]", kind)[0]) if isinstance(kind, list) else str(kind)


def spans(error: dict[str, Any]) -> list[dict[str, Any]]:
    """The unparsed spans of a partial parsing error; empty for any other kind of error."""
    if kind_of(error) != PARTIAL:
        return []
    return cast("list[dict[str, Any]]", error["type"][1])


def span_lines(unparsed: list[dict[str, Any]]) -> set[int]:
    return {n for span in unparsed for n in range(span["start"]["line"], span["end"]["line"] + 1)}


def fatal(error: dict[str, Any], root: Path) -> bool:
    """Any error but a partial parse fails, and so does a partial parse of the whole file."""
    unparsed = spans(error)
    if not unparsed:
        return True
    text = (root / slashed(error["path"])).read_text(encoding="utf-8", errors="replace")
    content = {n for n, line in enumerate(text.splitlines(), start=1) if line.strip()}
    return content <= span_lines(unparsed)


def describe(error: dict[str, Any], root: Path) -> str:
    """The report line of one error: what was left unanalyzed, by file and lines."""
    path = slashed(error.get("path"))
    unparsed = spans(error)
    if not unparsed:
        return f"erro do semgrep em {path or 'uma regra'}: {kind_of(error)}"
    if fatal(error, root):
        return f"{path}: arquivo não analisado, o semgrep não consegue lê-lo"
    lines = sorted({(int(s["start"]["line"]), int(s["end"]["line"])) for s in unparsed})
    ranges = ", ".join(str(a) if a == b else f"{a}-{b}" for a, b in lines)
    return f"trecho não analisado: {path}:{ranges}"


def pinned_version(root: Path) -> str:
    """The version after `semgrep==` in the requirements file; empty when there is none."""
    path = root / REQUIREMENTS
    text = path.read_text(encoding="utf-8") if path.is_file() else ""
    found = re.search(r"^semgrep==(\S+)$", text, re.MULTILINE)
    return found.group(1) if found else ""


def check_tool(root: Path, run: Run) -> list[str]:
    """The pinned semgrep must answer `--version` with exactly the pinned version."""
    expected = pinned_version(root)
    if not expected:
        return [f"{REQUIREMENTS} não fixa a versão do semgrep (`semgrep==<versão>`)"]
    outcome = run([TOOL, "--version", "--disable-version-check"], root)
    found = outcome.text.strip() if outcome.ok else "nenhum"
    install = f"instale com `pip install -r {REQUIREMENTS}`"
    problem = f"semgrep {expected} não encontrado (há: {found}); {install}"
    return [] if found == expected else [problem]


def rule_problems(results: dict[str, Any]) -> list[str]:
    """Rules without examples or with errors, rules that miss their examples, rules gone."""
    configs: dict[str, Any] = results.get("results") or {}
    checks = {rule: c for config in configs.values() for rule, c in config["checks"].items()}
    missed = [rule for rule, check in checks.items() if not check["passed"]]
    return [
        *(f"regra sem exemplos em {EXAMPLES}/: {c}" for c in results["config_missing_tests"]),
        *(f"arquivo de regras com erro: {c}" for c in results["config_with_errors"]),
        *(f"a regra {r} não acusa só as linhas marcadas nos exemplos" for r in missed),
        *(f"regra {r} ausente ou desligada em {RULES}/" for r in REQUIRED_RULES if r not in checks),
    ]


def narrowed(root: Path, run: Run) -> list[str]:
    """Semgrep's own reading of the rule folder: every required rule loads, none with `paths:`."""
    dump = run([TOOL, "show", "dump-config", RULES], root).text
    ids = re.findall(r'Rule\.id = \("([\w.-]+)", ', dump)
    loaded = {rule_id.rsplit(".", 1)[-1] for rule_id in ids}
    whole = dump.count("paths =") == dump.count("paths = None")
    unrestricted = whole and set(REQUIRED_RULES) <= loaded
    return [] if unrestricted else [f"regra de {RULES}/ com `paths:` ou que o semgrep não carrega"]


def check_rules(root: Path, run: Run) -> list[str]:
    """The rule files exist, none narrows its reach, and `semgrep --test` proves each one."""
    folder = root / RULES
    if not (folder.is_dir() and any(folder.glob("*.yml"))):
        return [f"conjunto de regras ausente: nenhum .yml em {RULES}/"]
    narrowed_rules = narrowed(root, run)
    outcome = run([TOOL, "--test", "--json", "--config", RULES, EXAMPLES, *QUIET], root)
    results = parse(outcome.text)
    if results is None or "config_missing_tests" not in results:
        return [*narrowed_rules, f"`{RULE_TESTS}` falhou sem relatório; rode-o para ver o motivo"]
    return [*narrowed_rules, *rule_problems(results)]


def scan_command(report: Path) -> list[str]:
    """Every file of the parts git does not ignore; nosemgrep comments are judged here."""
    command = [TOOL, "scan", "--config", RULES, "--json", "--output", str(report)]
    command += ["--disable-nosem", "--x-ignore-semgrepignore-files", "--max-target-bytes=0"]
    command += ["--exclude", EXAMPLES]
    return [*command, *QUIET, *PARTS]


def missing_parts(paths: tuple[str, ...]) -> list[str]:
    return [
        f"parte {part}/ sem analisador: nenhum arquivo {suffix} analisado"
        for part, suffix in PARTS.items()
        if not any(p.startswith(f"{part}/") and p.endswith(suffix) for p in paths)
    ]


def core_src_unparsed(errors: list[dict[str, Any]]) -> dict[str, int]:
    """Unparsed lines per file of core/src, the folder the ceiling guards."""
    files = {slashed(e.get("path")): len(span_lines(spans(e))) for e in errors}
    return {path: n for path, n in files.items() if path.startswith(FORBIDDEN_FOLDER) and n}


def unparsed_growth(locked: dict[str, int]) -> list[str]:
    """More unparsed lines in core/src than the declared ceiling fail, naming the files."""
    total = sum(locked.values())
    if total <= UNPARSED_CORE_SRC_LINES:
        return []
    where = f"{', '.join(sorted(locked))}; reescreva o trecho ou suba o teto em {SELF} com motivo"
    return [f"{total} linhas de core/src sem análise, teto {UNPARSED_CORE_SRC_LINES}: {where}"]


def comment_for(lines: Sequence[str], finding: Finding) -> re.Match[str] | None:
    """The dispensing comment at the end of the finding's line or alone on the line above."""
    padded = ["", *lines, ""]
    line, above = padded[finding.line], padded[finding.line - 1].lstrip()
    return COMMENT.search(line) or COMMENT.match(above)


def problem_of(comment: re.Match[str], finding: Finding) -> str:
    """Why the comment does not dispense the finding; empty when it does."""
    place = f"{finding.path}:{finding.line}"
    if finding.path.startswith(FORBIDDEN_FOLDER):
        return f"{place}: dispensa proibida em core/src; corrija o código ou a regra"
    named = {rule.strip().rsplit(".", 1)[-1] for rule in (comment["rules"] or "").split(",")}
    if finding.rule not in named:
        return f"{place}: a dispensa não nomeia a regra {finding.rule}"
    if len(comment["reason"].split()) < MIN_REASON_WORDS:
        return f"{place}: a dispensa de {finding.rule} não diz o motivo em pelo menos três palavras"
    return ""


def verdict(root: Path, finding: Finding) -> str:
    """The report line of a finding left open; empty when a comment validly dispenses it."""
    lines = (root / finding.path).read_text(encoding="utf-8", errors="replace").splitlines()
    comment = comment_for(lines, finding)
    if comment is None:
        return f"{finding.path}:{finding.line}: {finding.rule}"
    return problem_of(comment, finding)


def judge(root: Path, report: dict[str, Any]) -> Result:
    """Parts without analysis, unreadable files and open findings fail; partial spans are listed."""
    found = findings(report)
    errors = items(report, "errors")
    unreadable = [describe(e, root) for e in errors if fatal(e, root)]
    partial = [describe(e, root) for e in errors if not fatal(e, root)]
    paths = scanned(report)
    open_findings = [line for line in (verdict(root, f) for f in found) if line]
    locked = core_src_unparsed(errors)
    problems = [*missing_parts(paths), *unreadable, *unparsed_growth(locked), *open_findings]
    if problems:
        hint = [DISPENSING] if open_findings else []
        return Result(False, (f"{len(problems)} problema(s) na análise estática", *problems, *hint))
    summary = f"{len(paths)} arquivos de {', '.join(PARTS)} analisados, nenhum achado em aberto"
    below = UNPARSED_CORE_SRC_LINES - sum(locked.values())
    lower = f"core/src tem {below} linha(s) sem análise abaixo do teto: baixe-o em {SELF}"
    notes = [*partial, lower] if below > 0 else partial
    return Result(True, (f"{summary} ({len(found)} dispensado(s) no ponto)", *notes))


def scan(root: Path, run: Run) -> Result:
    with tempfile.TemporaryDirectory() as folder:
        report_path = Path(folder) / "report.json"
        outcome = run(scan_command(report_path), root)
        report = read(report_path)
    if not outcome.ok or report is None:
        state = "sem relatório" if report is None else "com saída de erro"
        problem = f"o semgrep falhou {state}; confira se existem {', '.join(PARTS)}"
        return Result(False, (problem, *tail(outcome.text)))
    return judge(root, report)


def check(root: Path, run: Run = run_process) -> Result:
    problems = check_tool(root, run) or check_rules(root, run)
    if problems:
        return Result(False, tuple(problems))
    return scan(root, run)


def main() -> int:
    result = check(Path.cwd())
    print("\n".join(result.details))
    return 0 if result.ok else 1


if __name__ == "__main__":
    sys.exit(main())
