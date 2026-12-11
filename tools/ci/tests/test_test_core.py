"""Tests for test_core: which project among the tests is a test project."""

from __future__ import annotations

import tempfile
import unittest
from pathlib import Path

from ci.shared import test_core

from . import fakes


class TestCoreTests(unittest.TestCase):
    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        self.root = Path(self._tmp.name)

    def test_a_library_that_is_no_test_project_is_not_one(self) -> None:
        fakes.write(
            self.root,
            "core/tests/Support/Support.csproj",
            "<Project><PropertyGroup><IsTestProject>false</IsTestProject></PropertyGroup></Project>",
        )

        library = self.root / "core/tests/Support/Support.csproj"
        self.assertFalse(test_core.is_test_project(library))
        self.assertTrue(test_core.is_test_project(self.root / "core/tests/Alpha/Alpha.csproj"))


if __name__ == "__main__":
    unittest.main()
