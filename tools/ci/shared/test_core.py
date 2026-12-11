"""Tells a test project of the core from a support library that sits among the tests."""

from __future__ import annotations

from pathlib import Path


def is_test_project(project: Path) -> bool:
    """A test project unless its file says `IsTestProject` is false; a missing file is one."""
    if not project.is_file():
        return True
    return "<IsTestProject>false</IsTestProject>" not in project.read_text(encoding="utf-8")
