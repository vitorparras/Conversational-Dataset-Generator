"""What the remote build compiles and formats: the reach of the diff or the whole solution."""

from __future__ import annotations

import tempfile
import unittest
from pathlib import Path

import remote_build

from . import support

FILES = {
    "core/src/Core.Domain/Core.Domain.csproj": (),
    "core/src/Core.Host/Core.Host.csproj": ("Core.Domain",),
    "core/tests/Core.Domain.Tests/Core.Domain.Tests.csproj": ("Core.Domain",),
    "core/tests/Core.Host.Tests/Core.Host.Tests.csproj": ("Core.Host",),
}
WHOLE = ["whole=true", "projects=", "files="]


def project(references: tuple[str, ...]) -> str:
    items = "".join(f'<ProjectReference Include="../{r}/{r}.csproj" />' for r in references)
    return f"<Project><ItemGroup>{items}</ItemGroup></Project>"


class RemoteBuildTests(unittest.TestCase):
    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        self.repo = support.repository(Path(self._tmp.name))
        files = {path: project(references) for path, references in FILES.items()}
        support.commit(self.repo, files, "chore: projetos")
        support.git(self.repo, "checkout", "-q", "-b", "feature")

    def outputs(self, changed: dict[str, str], *asked: str) -> list[str]:
        if changed:
            support.commit(self.repo, changed, "feat: a")
        return remote_build.outputs(support.context(self.repo), asked)

    def built(self, *names: str) -> str:
        paths = [(self.repo / f"core/tests/{n}/{n}.csproj").as_posix() for n in names]
        return f"projects={';'.join(paths)}"

    def test_builds_the_reached_projects_and_formats_the_files_of_the_diff(self) -> None:
        found = self.outputs({"core/src/Core.Host/A.cs": "class A {}"})

        expected = self.built("Core.Host.Tests")
        self.assertEqual(["whole=false", expected, "files=core/src/Core.Host/A.cs"], found)

    def test_a_document_builds_and_formats_nothing(self) -> None:
        self.assertEqual(["whole=false", "projects=", "files="], self.outputs({"docs/a.md": "# a"}))

    def test_the_test_projects_asked_for_are_built_even_out_of_reach(self) -> None:
        found = self.outputs({"docs/a.md": "# a"}, "Core.Domain.Tests")

        self.assertEqual(["whole=false", self.built("Core.Domain.Tests"), "files="], found)

    def test_a_file_that_forces_the_whole_build_builds_and_formats_the_solution(self) -> None:
        for path in (
            "core/Directory.Build.props",
            "core/Directory.Packages.props",
            "global.json",
            ".editorconfig",
            ".github/workflows/build-remoto.yml",
        ):
            with self.subTest(path=path):
                support.git(self.repo, "checkout", "-q", "-B", "feature", "main")

                self.assertEqual(WHOLE, self.outputs({path: "x"}))

    def test_another_workflow_builds_nothing(self) -> None:
        found = self.outputs({".github/workflows/outro.yml": "x"})

        self.assertEqual(["whole=false", "projects=", "files="], found)

    def test_an_empty_diff_builds_the_solution(self) -> None:
        self.assertEqual(WHOLE, self.outputs({}))

    def test_a_diff_that_cannot_be_read_builds_the_solution(self) -> None:
        context = support.context(self.repo, "nao-existe")

        self.assertEqual(WHOLE, remote_build.outputs(context, ()))

    def test_the_architecture_tests_need_the_solution(self) -> None:
        found = self.outputs({"docs/a.md": "# a"}, "Core.Tests.Architecture")

        self.assertEqual(WHOLE, found)


if __name__ == "__main__":
    unittest.main()
