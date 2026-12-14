"""The third-party licences: what the package carries, by the locks, and what each declares."""

from __future__ import annotations

import re
import tempfile
import unittest
from importlib.metadata import PackageMetadata, PathDistribution
from pathlib import Path
from unittest import mock

import third_party
from third_party import Package


def host_lock(**graphs: dict[str, dict[str, str]]) -> dict[str, object]:
    return {"version": 2, "dependencies": graphs}


def nuget(kind: str, version: str = "1.0.0") -> dict[str, str]:
    return {"type": kind, "resolved": version}


def project(dependencies: list[dict[str, object]], groups: dict[str, object]) -> dict[str, object]:
    return {
        "name": third_party.SERVICE,
        "version": "0.1.0",
        "dependencies": dependencies,
        "dev-dependencies": groups,
    }


def metadata(
    name: str = "sample", version: str = "1.0", **fields: str | list[str]
) -> PackageMetadata:
    """The metadata of an installed distribution whose METADATA file carries the fields."""
    lines = ["Metadata-Version: 2.4", f"Name: {name}", f"Version: {version}"]
    for field, value in fields.items():
        for item in value if isinstance(value, list) else [value]:
            lines.append(f"{field.replace('_', '-')}: " + item.replace("\n", "\n        "))
    with tempfile.TemporaryDirectory() as folder:
        Path(folder, "METADATA").write_text("\n".join(lines) + "\n", encoding="utf-8")
        return PathDistribution(Path(folder)).metadata


class CorePackagesTests(unittest.TestCase):
    def test_a_project_of_the_solution_is_not_a_third_party(self) -> None:
        lock = host_lock(
            net10=({"Npgsql": nuget("CentralTransitive"), "core.boundary": nuget("Project")})
        )

        self.assertEqual([Package("Npgsql", "1.0.0")], third_party.core_packages(lock))

    def test_an_analyzer_that_only_builds_is_not_carried(self) -> None:
        graph = {"SonarAnalyzer.CSharp": nuget("Direct"), "System.Text.Json": nuget("Transitive")}

        found = third_party.core_packages(host_lock(net10=graph))

        self.assertEqual([Package("System.Text.Json", "1.0.0")], found)

    def test_a_package_locked_for_each_target_is_listed_once(self) -> None:
        entry = {"System.Text.Encodings.Web": nuget("Transitive", "11.0.0")}

        found = third_party.core_packages(host_lock(net10=entry, linux=entry, windows=entry))

        self.assertEqual([Package("System.Text.Encodings.Web", "11.0.0")], found)


class ServicePackagesTests(unittest.TestCase):
    def test_a_package_reached_by_two_paths_is_listed_once(self) -> None:
        lock = {
            "package": [
                project([{"name": "web"}, {"name": "wire"}], {"pt-core-news-md": []}),
                {"name": "web", "version": "1.0", "dependencies": [{"name": "wire"}]},
                {"name": "wire", "version": "2.0"},
            ]
        }

        found = third_party.service_packages(lock, "linux")

        self.assertEqual([Package("web", "1.0"), Package("wire", "2.0")], found)

    def test_the_closure_follows_the_dependencies_and_the_carried_group(self) -> None:
        lock = {
            "package": [
                project([{"name": "web"}], {"pt-core-news-md": [{"name": "nlp"}]}),
                {"name": "web", "version": "1.0", "dependencies": [{"name": "wire"}]},
                {"name": "wire", "version": "2.0"},
                {"name": "nlp", "version": "3.0"},
            ]
        }

        found = third_party.service_packages(lock, "linux")

        self.assertEqual(
            [Package("nlp", "3.0"), Package("web", "1.0"), Package("wire", "2.0")], found
        )

    def test_the_development_group_is_not_carried(self) -> None:
        lock = {
            "package": [
                project([], {"dev": [{"name": "runner"}], "pt-core-news-md": []}),
                {"name": "runner", "version": "9.0"},
            ]
        }

        self.assertEqual([], third_party.service_packages(lock, "linux"))

    def test_an_extra_asked_for_brings_its_own_dependencies(self) -> None:
        lock = {
            "package": [
                project([{"name": "web", "extra": ["fast"]}], {"pt-core-news-md": []}),
                {
                    "name": "web",
                    "version": "1.0",
                    "optional-dependencies": {"fast": [{"name": "loop"}]},
                },
                {"name": "loop", "version": "4.0"},
            ]
        }

        found = third_party.service_packages(lock, "linux")

        self.assertEqual([Package("loop", "4.0"), Package("web", "1.0")], found)

    def test_a_dependency_whose_marker_names_another_platform_is_not_carried(self) -> None:
        lock = {
            "package": [
                project(
                    [{"name": "cli"}, {"name": "web", "marker": "sys_platform != 'emscripten'"}],
                    {"pt-core-news-md": []},
                ),
                {
                    "name": "cli",
                    "version": "1.0",
                    "dependencies": [{"name": "color", "marker": "sys_platform == 'win32'"}],
                },
                {"name": "color", "version": "0.4"},
                {"name": "web", "version": "2.0"},
            ]
        }

        linux = third_party.service_packages(lock, "linux")
        windows = third_party.service_packages(lock, "win32")

        self.assertEqual([Package("cli", "1.0"), Package("web", "2.0")], linux)
        self.assertEqual(
            [Package("cli", "1.0"), Package("color", "0.4"), Package("web", "2.0")], windows
        )

    def test_a_marker_the_inventory_cannot_read_is_refused_naming_it(self) -> None:
        marker = "python_full_version < '3.13'"
        lock = {
            "package": [
                project([{"name": "web", "marker": marker}], {"pt-core-news-md": []}),
                {"name": "web", "version": "1.0"},
            ]
        }

        with self.assertRaisesRegex(ValueError, re.escape(marker)):
            third_party.service_packages(lock, "linux")


class TargetsTests(unittest.TestCase):
    def test_a_package_of_every_target_says_all_and_one_of_some_names_them(self) -> None:
        by_target = {
            "linux-x64": [Package("web", "1.0")],
            "win-x64": [Package("color", "0.4"), Package("web", "1.0")],
        }

        found = third_party.with_targets(by_target)

        self.assertEqual(
            [Package("color", "0.4", targets="win-x64"), Package("web", "1.0", targets="todos")],
            found,
        )


class NugetLicenceTests(unittest.TestCase):
    def test_the_licence_expression_of_the_nuspec_is_the_licence(self) -> None:
        nuspec = (
            '<package><metadata><license type="expression">PostgreSQL</license>'
            "<licenseUrl>https://licenses.nuget.org/PostgreSQL</licenseUrl></metadata></package>"
        )

        self.assertEqual("PostgreSQL", third_party.nuget_licence(nuspec))

    def test_without_an_expression_the_licence_address_is_the_licence(self) -> None:
        nuspec = "<package><metadata><licenseUrl>https://example.invalid/terms</licenseUrl></metadata></package>"

        self.assertEqual("https://example.invalid/terms", third_party.nuget_licence(nuspec))

    def test_a_licence_in_a_file_names_the_file_and_not_a_licence(self) -> None:
        nuspec = (
            '<package><metadata><license type="file">LICENSE.txt</license>'
            "<licenseUrl>https://aka.ms/deprecateLicenseUrl</licenseUrl></metadata></package>"
        )

        self.assertEqual("no arquivo LICENSE.txt do pacote", third_party.nuget_licence(nuspec))

    def test_the_spaces_around_each_field_are_not_part_of_the_licence(self) -> None:
        cases = {
            '<license type="expression">\n  PostgreSQL\n</license>': "PostgreSQL",
            '<license  version="1.0.0" type="file"> LICENSE.txt </license>': (
                "no arquivo LICENSE.txt do pacote"
            ),
            "<licenseUrl> https://example.invalid/terms </licenseUrl>": (
                "https://example.invalid/terms"
            ),
        }

        for nuspec, licence in cases.items():
            self.assertEqual(licence, third_party.nuget_licence(nuspec), nuspec)

    def test_a_licence_in_a_file_wins_over_an_expression_declared_before_it(self) -> None:
        nuspec = (
            '<license type="expression">MIT</license><license type="file">LICENSE.txt</license>'
        )

        self.assertEqual("no arquivo LICENSE.txt do pacote", third_party.nuget_licence(nuspec))

    def test_of_two_licence_fields_the_first_is_the_licence(self) -> None:
        nuspec = '<license type="expression">MIT</license><license>Apache-2.0</license>'

        self.assertEqual("MIT", third_party.nuget_licence(nuspec))

    def test_a_nuspec_that_declares_nothing_says_so(self) -> None:
        self.assertEqual("não declarada", third_party.nuget_licence("<package/>"))


class PythonLicenceTests(unittest.TestCase):
    def test_the_licence_expression_wins_over_the_other_fields(self) -> None:
        declared = metadata(
            License_Expression="BSD-3-Clause",
            License="BSD",
            Classifier=["License :: OSI Approved :: MIT License"],
        )

        self.assertEqual("BSD-3-Clause", third_party.python_licence(declared))

    def test_without_an_expression_the_licence_field_of_one_line_is_the_licence(self) -> None:
        declared = metadata(
            License="CC BY-SA 4.0", Classifier=["License :: OSI Approved :: MIT License"]
        )

        self.assertEqual("CC BY-SA 4.0", third_party.python_licence(declared))

    def test_a_licence_field_with_the_whole_text_gives_way_to_the_classifier(self) -> None:
        declared = metadata(
            License="Copyright x\nPermission is granted",
            Classifier=["Topic :: Text", "License :: OSI Approved :: MIT License"],
        )

        self.assertEqual("MIT License", third_party.python_licence(declared))

    def test_metadata_that_declares_nothing_says_so(self) -> None:
        self.assertEqual("não declarada", third_party.python_licence(metadata()))


class PythonNoticesTests(unittest.TestCase):
    def test_the_installed_name_matches_the_locked_one_whatever_its_separator(self) -> None:
        installed = [metadata("typing_extensions", "4.16.0", License_Expression="PSF-2.0")]

        found = third_party.python_notices([Package("typing-extensions", "4.16.0")], installed)

        self.assertEqual([Package("typing-extensions", "4.16.0", "PSF-2.0")], found)

    def test_a_package_installed_in_another_version_is_refused(self) -> None:
        installed = [metadata("spacy", "3.8.6", License="MIT")]

        with self.assertRaisesRegex(LookupError, "spacy 3.8.7"):
            third_party.python_notices([Package("spacy", "3.8.7")], installed)

    def test_a_package_not_installed_is_refused(self) -> None:
        with self.assertRaisesRegex(LookupError, "spacy 3.8.7"):
            third_party.python_notices([Package("spacy", "3.8.7")], [])


EMBEDDED = [Package("CPython", "3.12.13", "PSF-2.0")]


class RenderTests(unittest.TestCase):
    def test_each_package_is_a_row_with_its_version_licence_and_targets(self) -> None:
        text = third_party.render(
            [Package("Npgsql", "11.0.0", "PostgreSQL")],
            [Package("colorama", "0.4.6", "BSD License", "win-x64")],
            EMBEDDED,
        )

        self.assertIn("| Npgsql | 11.0.0 | PostgreSQL |", text)
        self.assertIn("| colorama | 0.4.6 | BSD License | win-x64 |", text)
        self.assertIn("| CPython | 3.12.13 | PSF-2.0 |", text)
        self.assertLess(text.index("Npgsql"), text.index("colorama"))

    def test_the_document_declares_its_authority_after_the_title(self) -> None:
        lines = third_party.render([], [], []).splitlines()

        self.assertTrue(lines[0].startswith("# "))
        self.assertTrue(lines[2].startswith("> Descrição."))


class EmbeddedTests(unittest.TestCase):
    def test_the_runtime_comes_from_the_sdk_and_the_interpreter_from_the_folder_build(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            (root / "global.json").write_text('{"sdk": {"version": "10.0.404"}}', encoding="utf-8")
            build = root / "tools" / "build-service"
            build.mkdir(parents=True)
            (build / "service_folder.py").write_text('PYTHON_VERSION = "3.12.13"\n', "utf-8")

            found = third_party.embedded(root)

        self.assertEqual(
            [
                Package(third_party.DOTNET_RUNTIME, "o do SDK 10.0.404", "MIT"),
                Package(third_party.PYTHON_INTERPRETER, "3.12.13", "PSF-2.0"),
            ],
            found,
        )

    def test_a_folder_build_without_the_interpreter_version_is_refused(self) -> None:
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            (root / "global.json").write_text('{"sdk": {"version": "10.0.404"}}', encoding="utf-8")
            build = root / "tools" / "build-service"
            build.mkdir(parents=True)
            (build / "service_folder.py").write_text("VERSION = 3\n", "utf-8")

            with self.assertRaisesRegex(LookupError, "PYTHON_VERSION"):
                third_party.embedded(root)


class ServiceTargetsTests(unittest.TestCase):
    def test_each_published_target_is_read_with_its_platform(self) -> None:
        self.assertEqual({"linux-x64": "linux", "win-x64": "win32"}, third_party.PLATFORMS)

    def test_the_service_inventory_reads_the_lock_once_per_target(self) -> None:
        asked: list[str] = []

        def packages(_lock: object, platform: str) -> list[Package]:
            asked.append(platform)
            return [Package("color", "0.4")] if platform == "win32" else []

        def notices(found: list[Package], _installed: object) -> list[Package]:
            return found

        with (
            mock.patch.object(third_party, "service_packages", side_effect=packages),
            mock.patch.object(third_party, "python_notices", side_effect=notices),
            tempfile.TemporaryDirectory() as folder,
        ):
            found = third_party._service(Path(folder))  # pyright: ignore[reportPrivateUsage]

        self.assertEqual(["linux", "win32"], asked)
        self.assertEqual([Package("color", "0.4", targets="win-x64")], found)


if __name__ == "__main__":
    unittest.main()
