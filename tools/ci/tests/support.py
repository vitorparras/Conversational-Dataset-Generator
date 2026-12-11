"""A synthetic git repository and a way to run a script of tools/ci in it as the runner does."""

from __future__ import annotations

import os
import shutil
import subprocess
from collections.abc import Sequence
from pathlib import Path

CI = Path(__file__).resolve().parents[1]
BASH = shutil.which("bash")
IDENTITY = (
    "-c",
    "user.name=ZQX-MARKER-7731",
    "-c",
    "user.email=zqx@example.invalid",
    "-c",
    "commit.gpgsign=false",
)


def git(repo: Path, *args: str) -> str:
    done = subprocess.run(
        ["git", *IDENTITY, *args], cwd=repo, check=True, capture_output=True, text=True
    )
    return done.stdout.strip()


def repository(path: Path) -> Path:
    """One commit on `main` and a `change` branch checked out on top of it."""
    git(path, "init", "-q", "-b", "main")
    (path / "README.md").write_text("base\n", encoding="utf-8")
    git(path, "add", ".")
    git(path, "commit", "-q", "-m", "base")
    git(path, "checkout", "-q", "-b", "change")
    return path


def commit_files(repo: Path, names: Sequence[str], lines_each: int) -> None:
    """Writes every named file with ``lines_each`` lines and commits them on the current branch."""
    for name in names:
        target = repo / name
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_text("x\n" * lines_each, encoding="utf-8", newline="\n")
    git(repo, "add", ".")
    git(repo, "commit", "-q", "-m", "change")


def git_failing_on(folder: Path, argument: str) -> dict[str, str]:
    """An environment whose `git` fails every call that has ``argument`` and runs the rest."""
    real = shutil.which("git")
    assert real is not None
    fake = folder / "git"
    fake.write_text(
        "#!/usr/bin/env bash\n"
        f'case " $* " in *" {argument} "*) echo "fatal: bad revision" >&2; exit 128;; esac\n'
        f'exec "{Path(real).as_posix()}" "$@"\n',
        encoding="utf-8",
        newline="\n",
    )
    fake.chmod(0o755)
    return {**os.environ, "PATH": f"{folder}{os.pathsep}{os.environ['PATH']}"}


def run(
    script: str, repo: Path, *args: str, env: dict[str, str] | None = None
) -> tuple[int, list[str]]:
    """The exit code and the output lines of ``bash tools/ci/<script> args`` run in ``repo``."""
    assert BASH is not None
    done = subprocess.run(
        [BASH, str(CI / script), *args],
        cwd=repo,
        env=env,
        capture_output=True,
        text=True,
        encoding="utf-8",
        check=False,
    )
    return done.returncode, (done.stdout + done.stderr).splitlines()
