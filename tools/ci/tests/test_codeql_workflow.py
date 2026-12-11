"""Tests for what the CodeQL analysis reads: the two required languages on the pull request, the
workflows and the screen script too on main and the schedule, the extended security queries, and
never the examples the semgrep rules are tested against."""

from __future__ import annotations

import json
import re
import unittest
from pathlib import Path
from typing import Any, cast

import yaml

from . import fakes

ROOT = fakes.CI.parents[1]
CODEQL = ROOT / ".github" / "workflows" / "codeql.yml"
CONFIG = ROOT / ".github" / "codeql" / "codeql-config.yml"
RULE_EXAMPLES = ROOT / "tools" / "ci" / "tests" / "semgrep"
RULE_MARK = re.compile(r"^\s*(#|//) ruleid: ", re.MULTILINE)
REQUIRED = ["csharp", "python"]
BY_EVENT = re.compile(
    r"^\$\{\{ fromJSON\(github\.event_name == 'pull_request' && "
    r"'(\[.*?\])' \|\| '(\[.*?\])'\) \}\}$"
)


def analyze() -> dict[str, Any]:
    jobs = yaml.safe_load(CODEQL.read_text(encoding="utf-8"))["jobs"]
    return cast("dict[str, Any]", jobs["analyze"])


def languages() -> tuple[list[str], list[str]]:
    found = BY_EVENT.match(analyze()["strategy"]["matrix"]["language"])
    assert found is not None, "the languages are chosen by the event"
    return json.loads(found[1]), json.loads(found[2])


def marks_a_rule(path: Path) -> bool:
    text = path.read_text(encoding="utf-8", errors="ignore") if path.is_file() else ""
    return RULE_MARK.search(text) is not None


def step(uses: str) -> dict[str, Any]:
    return next(s for s in analyze()["steps"] if str(s.get("uses", "")).startswith(uses))


class CodeqlLanguagesTests(unittest.TestCase):
    def test_the_pull_request_analyzes_only_the_required_languages(self) -> None:
        self.assertEqual(languages()[0], REQUIRED)

    def test_main_and_the_schedule_add_the_workflows_and_the_screen_script(self) -> None:
        self.assertEqual(languages()[1], [*REQUIRED, "actions", "javascript-typescript"])

    def test_only_csharp_is_built_for_the_extraction(self) -> None:
        build_mode = step("github/codeql-action/init@")["with"]["build-mode"]

        self.assertEqual(build_mode, "${{ matrix.language == 'csharp' && 'manual' || 'none' }}")


class CodeqlConfigurationTests(unittest.TestCase):
    def setUp(self) -> None:
        self.config = yaml.safe_load(CONFIG.read_text(encoding="utf-8"))

    def test_the_analysis_reads_the_repository_configuration(self) -> None:
        init = step("github/codeql-action/init@")["with"]

        self.assertEqual(init["config-file"], "./.github/codeql/codeql-config.yml")

    def test_the_extended_security_queries_run(self) -> None:
        init = step("github/codeql-action/init@")["with"]

        self.assertEqual(init["queries"], "security-extended")
        self.assertNotIn("queries", self.config)

    def test_the_examples_of_the_semgrep_rules_are_left_out(self) -> None:
        examples = {path.parent for path in (ROOT / "tools").rglob("*.*") if marks_a_rule(path)}

        self.assertEqual(examples, {RULE_EXAMPLES})
        self.assertIn(RULE_EXAMPLES.relative_to(ROOT).as_posix(), self.config["paths-ignore"])


if __name__ == "__main__":
    unittest.main()
