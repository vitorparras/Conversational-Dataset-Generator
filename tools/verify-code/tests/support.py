"""Shared helpers for the tests of tools/verify-code: module loading, a fake runner, a git fixture.

Every repository the tests build is synthetic and lives in a temporary directory.
"""

from __future__ import annotations

import importlib.util
import re
import shutil
import subprocess
import sys
from collections.abc import Mapping, Sequence
from dataclasses import dataclass, field
from pathlib import Path
from types import ModuleType

from steps import areas_doc
from steps.common import OUTPUT_DIRECTORY, CommandOutcome, Context, RunCommand, run_process

VERIFY_CODE = Path(__file__).resolve().parents[1]
SUCCESS = CommandOutcome(True, "")

SOLUTION_WITH_TESTS = (
    "<Solution>\n"
    '  <Project Path="src/Core.Host/Core.Host.csproj" />\n'
    '  <Project Path="tests/Alpha.Tests/Alpha.Tests.csproj" />\n'
    '  <Project Path="tests/Beta.Tests/Beta.Tests.csproj" />\n'
    "</Solution>\n"
)

PYPROJECT_WITH_TESTS = (
    "[project]\n"
    'name = "language-service"\n'
    'version = "0.1.0"\n'
    "[tool.coverage.run]\n"
    'source = ["language_service"]\n'
)

FIXTURE_IDENTITY = (
    "-c",
    "user.name=ZQX-MARKER-7731",
    "-c",
    "user.email=zqx@example.invalid",
    "-c",
    "commit.gpgsign=false",
)


def load_verify() -> ModuleType:
    """Imports verify.py under a name that does not collide with the verify-docs module."""
    spec = importlib.util.spec_from_file_location("verify_code", VERIFY_CODE / "verify.py")
    assert spec is not None and spec.loader is not None
    module = importlib.util.module_from_spec(spec)
    sys.modules["verify_code"] = module
    spec.loader.exec_module(module)
    return module


@dataclass
class FakeRunner:
    """Answers every command with one outcome after writing the given files; records them all."""

    outcome: CommandOutcome = SUCCESS
    files: Mapping[str, str] = field(default_factory=dict[str, str])
    write_into: Path | None = None
    commands: list[list[str]] = field(default_factory=list[list[str]])

    def __call__(self, command: Sequence[str], cwd: Path) -> CommandOutcome:
        self.commands.append(list(command))
        for name, content in self.files.items():
            assert self.write_into is not None
            (self.write_into / name).write_text(content, encoding="utf-8")
        return self.outcome


def context(
    root: Path, run: RunCommand | None = None, base: str | None = None, head_only: bool = False
) -> Context:
    """A context on ``root``; without a fake, commands really run."""
    runner = run if run is not None else run_process
    return Context(root, root / OUTPUT_DIRECTORY, runner, base, head_only=head_only)


def write(root: Path, relative: str, content: str) -> None:
    target = root / relative
    target.parent.mkdir(parents=True, exist_ok=True)
    target.write_text(content, encoding="utf-8", newline="\n")


TABLE_HEADER = "| Área | Projeto/pacote | Piso | Crítica | Motivo |"


def write_areas(root: Path, table: str) -> None:
    """Replaces the area folder of ``root`` by one file per row of a table with ``TABLE_HEADER``,
    so a test can keep its areas as the rows of one text."""
    folder = root / areas_doc.FOLDER
    shutil.rmtree(folder, ignore_errors=True)
    for line in table.splitlines():
        cells = [cell.strip() for cell in line.strip().strip("|").split("|")]
        if not line.startswith("| ") or len(cells) != len(areas_doc.FIELDS) + 1:
            continue
        if line == TABLE_HEADER:
            continue
        name, prefix, floor, critical, reason = cells
        lines = (f"# {name}", "", "> Operacional.", "", f"- Projeto/pacote: {prefix}")
        fields = (f"- Piso: {floor}", f"- Crítica: {critical}", f"- Motivo: {reason}")
        write(folder, f"{prefix.strip('`')}.md", "\n".join((*lines, *fields, "")))


def trx(project: str, executed: int, failed: int, skipped: str = "") -> str:
    """A TRX report reduced to what the step reads: counters, one assembly, one skip reason."""
    skip = (
        '  <Results><UnitTestResult testName="s" outcome="NotExecuted">'
        f"<Output><StdOut>{skipped}</StdOut></Output></UnitTestResult></Results>\n"
        if skipped
        else ""
    )
    return _trx_document(project, _counters(executed, failed, 1 if skipped else 0), skip)


def trx_timed(project: str, executed: int, start: str, finish: str) -> str:
    """A passing TRX report that also says when its run started and finished."""
    times = f'  <Times creation="{start}" queuing="{start}" start="{start}" finish="{finish}" />\n'
    return _trx_document(project, times + _counters(executed, 0, 0), "")


def trx_failing(project: str, executed: int, name: str, message: str) -> str:
    """A TRX report with one failed test, which has the name and the message given."""
    failure = (
        f'  <Results><UnitTestResult testName="{name}" outcome="Failed"><Output><ErrorInfo>'
        f"<Message>{message}</Message></ErrorInfo></Output></UnitTestResult></Results>\n"
    )
    return _trx_document(project, _counters(executed, 1, 0), failure)


def _counters(executed: int, failed: int, not_executed: int) -> str:
    return (
        f'  <ResultSummary><Counters total="{executed}" executed="{executed}" '
        f'passed="{executed - failed}" failed="{failed}" notExecuted="{not_executed}" />'
        "</ResultSummary>\n"
    )


def _trx_document(project: str, counters: str, results: str) -> str:
    return (
        '<?xml version="1.0" encoding="utf-8"?>\n'
        '<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">\n'
        f"{counters}"
        f'  <TestDefinitions><UnitTest name="t" id="1"><TestMethod codeBase="bin/{project}.dll" '
        'className="c" name="t" /></UnitTest></TestDefinitions>\n'
        f"{results}"
        "</TestRun>\n"
    )


def junit(tests: int, failures: int, skipped: int = 0) -> str:
    """A JUnit report reduced to what the step reads: one suite and its counters."""
    return (
        '<?xml version="1.0" encoding="utf-8"?>\n'
        f'<testsuites><testsuite name="pytest" errors="0" failures="{failures}" '
        f'skipped="{skipped}" tests="{tests}" time="0.1" /></testsuites>\n'
    )


def git(repo: Path, *args: str) -> None:
    subprocess.run(["git", *FIXTURE_IDENTITY, *args], cwd=repo, check=True, capture_output=True)


def workflow_job(text: str, name: str) -> str:
    """The text of one job of a workflow, from its key up to the next job."""
    start = text.index(f"\n  {name}:\n") + 1
    following = re.search(r"^  \w+:\n", text[start + 1 :], re.MULTILINE)
    return text[start : start + 1 + following.start()] if following else text[start:]


def git_output(repo: Path, *args: str) -> str:
    done = subprocess.run(
        ["git", *FIXTURE_IDENTITY, *args], cwd=repo, check=True, capture_output=True, text=True
    )
    return done.stdout.strip()


def git_repository(path: Path) -> Path:
    """A repository with one commit on `main` and a `change` branch checked out on top of it."""
    git(path, "init", "-q", "-b", "main")
    write(path, "README.md", "base\n")
    git(path, "add", ".")
    git(path, "commit", "-q", "-m", "base")
    git(path, "checkout", "-q", "-b", "change")
    return path


def numbered_files(prefix: str, count: int) -> list[str]:
    return [f"{prefix}{index}.cs" for index in range(count)]


def commit_files(repo: Path, names: Sequence[str], lines_each: int) -> None:
    """Writes every named file with ``lines_each`` lines and commits them on the current branch."""
    for name in names:
        write(repo, name, "x\n" * lines_each)
    git(repo, "add", ".")
    git(repo, "commit", "-q", "-m", "change")


def coverage_lines(hits: str) -> str:
    """Line elements numbered from 1, one per space-separated hit count."""
    counts = hits.split()
    return "".join(f'<line number="{n}" hits="{h}" />' for n, h in enumerate(counts, start=1))


def cobertura(package: str, *classes: tuple[str, str, str]) -> str:
    """A Cobertura report of one package; each class is (name, file, hit counts), and its lines
    are repeated under a method, as the core's coverage tool writes them."""
    body = "".join(
        f'<class name="{name}" filename="{file}"><methods><method name="m"><lines>'
        f"{coverage_lines(hits)}</lines></method></methods>"
        f"<lines>{coverage_lines(hits)}</lines></class>"
        for name, file, hits in classes
    )
    return (
        '<?xml version="1.0" encoding="utf-8"?>\n'
        f'<coverage><packages><package name="{package}"><classes>{body}</classes></package>'
        "</packages></coverage>\n"
    )


def coverage_py(source: Path, *modules: tuple[str, str]) -> str:
    """A coverage.py XML report; each module is (file relative to ``source``, hit counts)."""
    body = "".join(
        f'<class name="{Path(file).name}" filename="{file}"><methods />'
        f"<lines>{coverage_lines(hits)}</lines></class>"
        for file, hits in modules
    )
    return (
        '<?xml version="1.0" ?>\n'
        f"<coverage><sources><source>{source.as_posix()}</source></sources>"
        f'<packages><package name="p"><classes>{body}</classes></package></packages></coverage>\n'
    )
