"""Tests for what every workflow job keeps: a timeout, a runner image that does not move by itself,
a checkout that leaves no credential behind and a shell that reads the event only through env."""

from __future__ import annotations

import re
import unittest
from collections.abc import Iterator
from pathlib import Path
from typing import Any, cast

import yaml

from . import fakes

GITHUB = fakes.CI.parents[1] / ".github"
WORKFLOWS = sorted(GITHUB.glob("workflows/*.yml"))
ACTIONS = sorted(GITHUB.glob("actions/*/action.yml"))
MOVING_IMAGE = re.compile(r"\b(ubuntu|windows|macos)-latest\b")
EXPRESSION = re.compile(r"\$\{\{\s*(.*?)\s*\}\}", re.DOTALL)


def load(path: Path) -> dict[str, Any]:
    return cast("dict[str, Any]", yaml.safe_load(path.read_text(encoding="utf-8")))


def jobs() -> Iterator[tuple[str, dict[str, Any]]]:
    for path in WORKFLOWS:
        for name, job in load(path)["jobs"].items():
            yield f"{path.name}:{name}", job


def steps() -> Iterator[tuple[str, dict[str, Any]]]:
    for where, job in jobs():
        for step in job.get("steps", []):
            yield where, step
    for path in ACTIONS:
        for step in load(path)["runs"].get("steps", []):
            yield path.parent.name, step


def matrix_keys(job: dict[str, Any]) -> set[str]:
    """The names a job's matrix defines: its own keys and the keys of each `include` entry."""
    matrix = job.get("strategy", {}).get("matrix", {})
    if not isinstance(matrix, dict):
        return set()
    matrix = cast("dict[str, Any]", matrix)
    keys = {key for key in matrix if key not in ("include", "exclude")}
    return keys | {key for entry in matrix.get("include", []) for key in entry}


def shell_lines() -> Iterator[tuple[str, str, set[str]]]:
    """Each `run:` with the matrix names its job defines; an action's steps have no matrix."""
    for where, job in jobs():
        for step in job.get("steps", []):
            yield where, str(step.get("run", "")), matrix_keys(job)
    for path in ACTIONS:
        for step in load(path)["runs"].get("steps", []):
            yield path.parent.name, str(step.get("run", "")), set()


def checkouts() -> Iterator[tuple[str, dict[str, Any]]]:
    return (
        (where, step) for where, step in steps() if "actions/checkout@" in str(step.get("uses"))
    )


class WorkflowHardeningTests(unittest.TestCase):
    def test_the_files_and_the_checkouts_are_found(self) -> None:
        self.assertGreaterEqual((len(WORKFLOWS), len(ACTIONS)), (6, 3))
        self.assertGreater(len(list(checkouts())), 20)

    def test_every_job_has_a_timeout(self) -> None:
        for where, job in jobs():
            with self.subTest(job=where):
                self.assertIsInstance(job.get("timeout-minutes"), int)

    def test_no_runner_image_follows_latest(self) -> None:
        for path in WORKFLOWS:
            with self.subTest(path=path.name):
                self.assertNotRegex(path.read_text(encoding="utf-8"), MOVING_IMAGE)

    def test_every_checkout_drops_the_credential(self) -> None:
        for where, step in checkouts():
            with self.subTest(job=where):
                self.assertIs(step.get("with", {}).get("persist-credentials"), False)

    def test_a_shell_line_interpolates_only_a_name_of_its_job_matrix(self) -> None:
        for where, run, keys in shell_lines():
            for expression in EXPRESSION.findall(run):
                with self.subTest(job=where, expression=expression):
                    self.assertRegex(expression, r"^matrix\.[\w-]+$")
                    self.assertIn(expression.removeprefix("matrix."), keys)

    def test_the_matrix_names_are_the_keys_and_the_keys_of_each_include(self) -> None:
        job = {"strategy": {"matrix": {"os": ["a"], "include": [{"part": "x", "results": "y"}]}}}

        self.assertEqual({"os", "part", "results"}, matrix_keys(job))
        self.assertEqual(set(), matrix_keys({"steps": []}))
        self.assertEqual({"module"}, matrix_keys({"strategy": {"matrix": {"module": "${{ x }}"}}}))


if __name__ == "__main__":
    unittest.main()
