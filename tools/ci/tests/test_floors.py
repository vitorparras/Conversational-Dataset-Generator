"""The floors of docs/operacao/areas judged over the report ReportGenerator merged."""

from __future__ import annotations

import contextlib
import io
import os
import tempfile
import unittest
from pathlib import Path
from unittest import mock

from .. import floors
from ..shared import common

AREAS = (
    ("Registro do núcleo", "Core.Platform.Logging", "90 %", "sim", "crítica"),
    ("Plataforma", "Core.Platform", "80 %", "não", "demais pastas"),
    ("Contrato", "Core.Boundary.Contracts", "isento", "não", "só tipos"),
    ("Texto", "Core.Boundary.Text", "90 %", "sim", "ainda sem código"),
    ("Autenticação", "language_service.auth", "90 %", "sim", "segredo"),
    ("Serviço", "language_service", "80 %", "não", "demais módulos"),
    ("Ferramentas", "tools", "50 %", "não", "scripts"),
)
LOGGING = "Core.Platform.Logging.Formatter"
STARTUP = "Core.Platform.Startup.Runner"
MERGED = ".verify-code/coverage/Cobertura.xml"
LEG = ".verify-code/core/a.cobertura.xml"


def lines(hits: str) -> str:
    return "".join(f'<line number="{n}" hits="{h}"/>' for n, h in enumerate(hits.split(), start=1))


class FloorsTests(unittest.TestCase):
    def setUp(self) -> None:
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.root = Path(folder.name)
        self.areas(AREAS)
        self.classes: list[tuple[str, str, str, str]] = []
        patch = mock.patch.dict(os.environ)
        patch.start()
        self.addCleanup(patch.stop)
        os.environ.pop(common.SUMMARY, None)

    def write(self, relative: str, text: str) -> Path:
        path = self.root / relative
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text, encoding="utf-8", newline="\n")
        return path

    def areas(self, rows: tuple[tuple[str, str, str, str, str], ...]) -> None:
        for name, prefix, floor, critical, reason in rows:
            self.write(
                f"docs/operacao/areas/{prefix}.md",
                f"# {name}\n\n> Operacional.\n\n- Projeto/pacote: `{prefix}`\n- Piso: {floor}\n"
                f"- Crítica: {critical}\n- Motivo: {reason}\n",
            )

    def core(self, name: str, file: str, hits: str, package: str = "Core.Platform") -> None:
        self.classes.append((package, name, (self.root / file).as_posix(), hits))

    def module(self, file: str, hits: str) -> None:
        """A module as ReportGenerator writes it from coverage.py: the file joined to its source."""
        self.classes.append(("src.language_service", Path(file).name, f"{self.root}/{file}", hits))

    def merged(self) -> str:
        body = "".join(
            f'<package name="{package}"><classes><class name="{name}" filename="{file}">'
            f'<methods><method name="m"><lines>{lines(hits)}</lines></method></methods>'
            f"<lines>{lines(hits)}</lines></class></classes></package>"
            for package, name, file, hits in self.classes
        )
        return f'<?xml version="1.0"?>\n<coverage><packages>{body}</packages></coverage>\n'

    def judge(self, *reports: str) -> tuple[int, list[str]]:
        merged = self.write(MERGED, self.merged())
        legs = reports or (str(self.write(LEG, "<coverage/>\n")),)
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            code = floors.main([str(merged), *legs], self.root)
        return code, out.getvalue().splitlines()


class AreaFloorTests(FloorsTests):
    def test_an_area_below_its_floor_fails_naming_area_floor_and_lines(self) -> None:
        self.core(LOGGING, "core/src/Core.Platform/Logging/Formatter.cs", "1 0")

        code, out = self.judge()

        self.assertEqual(code, 1)
        self.assertEqual(
            out[0], "Registro do núcleo: medido 50,0 %, abaixo do piso de 90 % (1 de 2 linhas)"
        )

    def test_an_area_exactly_at_its_floor_passes(self) -> None:
        self.core(LOGGING, "L.cs", "1 1 1 1 1 1 1 1 1 0")

        code, out = self.judge()

        self.assertEqual(code, 0)
        self.assertIn("Registro do núcleo: 90,0 % atende ao piso de 90 %", out)

    def test_a_share_just_under_the_floor_is_cut_not_rounded_up_to_it(self) -> None:
        self.core(LOGGING, "L.cs", "1 " * 8999 + "0 " * 1001)

        code, out = self.judge()

        self.assertEqual(code, 1)
        self.assertIn("medido 89,9 %, abaixo do piso de 90 %", out[0])

    def test_the_floor_is_the_one_the_document_declares(self) -> None:
        self.core(STARTUP, "S.cs", "1 1 1 0")
        self.assertEqual(self.judge()[0], 1)

        self.areas((("Plataforma", "Core.Platform", "70 %", "não", "demais pastas"),))
        code, out = self.judge()

        self.assertEqual(code, 0)
        self.assertIn("Plataforma: 75,0 % atende ao piso de 70 %", out)

    def test_an_exempt_area_is_not_compared(self) -> None:
        self.core("Core.Boundary.Contracts.Shape", "C.cs", "0 0", package="Core.Boundary")

        code, out = self.judge()

        self.assertEqual(code, 0)
        self.assertIn("Contrato: isento, nada se compara (medido 0,0 %)", out)

    def test_an_area_with_a_floor_and_no_code_yet_does_not_fail(self) -> None:
        self.core(LOGGING, "L.cs", "1")

        code, out = self.judge()

        self.assertEqual(code, 0)
        self.assertIn("Texto: sem código (0 de 0); o piso de 90 % vale quando houver linha", out)

    def test_an_area_whose_project_is_on_disk_but_no_line_was_read_fails(self) -> None:
        self.areas((("Contorno", "Core.Boundary", "80 %", "não", "projeto"),))
        self.write("core/src/Core.Boundary/Core.Boundary.csproj", "<Project />\n")
        self.core(LOGGING, "L.cs", "1")

        code, out = self.judge()

        self.assertEqual(code, 1)
        self.assertIn("Contorno: código sem medição: nenhum relatório cobre `Core.Boundary`", out)

    def test_only_the_areas_of_the_measured_code_are_judged(self) -> None:
        self.core(LOGGING, "L.cs", "1")

        _, out = self.judge()

        self.assertFalse([line for line in out if "Serviço" in line or "Ferramentas" in line])


class UnitTests(FloorsTests):
    def test_a_line_that_ran_in_any_copy_counts_once_as_run(self) -> None:
        self.core(LOGGING, "L.cs", "0 0")
        self.core(f"{LOGGING}.Closure", "L.cs", "1 0")

        _, out = self.judge()

        self.assertIn("medido 50,0 %, abaixo do piso de 90 % (1 de 2 linhas)", out[0])

    def test_a_line_that_ran_counts_as_run_whichever_copy_comes_first(self) -> None:
        self.core(LOGGING, "L.cs", "1 0")
        self.core(f"{LOGGING}.Closure", "L.cs", "0 0")

        _, out = self.judge()

        self.assertIn("medido 50,0 %, abaixo do piso de 90 % (1 de 2 linhas)", out[0])

    def test_a_class_outside_the_namespace_of_its_assembly_goes_under_it(self) -> None:
        self.core("Startup.Runner", "S.cs", "1 1", package="Core.Platform")

        code, out = self.judge()

        self.assertEqual(code, 0)
        self.assertIn("Plataforma: 100,0 % atende ao piso de 80 %", out)

    def test_a_service_module_is_named_from_its_path(self) -> None:
        self.module("language-service/src/language_service/auth.py", "1 0")

        code, out = self.judge()

        self.assertEqual(code, 1)
        self.assertIn("Autenticação: medido 50,0 %, abaixo do piso de 90 %", out[0])

    def test_a_tools_module_falls_in_the_tools_area(self) -> None:
        self.module("tools/ci/floors.py", "1 1 0")

        code, out = self.judge()

        self.assertEqual(code, 0)
        self.assertIn("Ferramentas: 66,7 % atende ao piso de 50 %", out)

    def test_code_no_area_owns_fails_naming_it(self) -> None:
        self.core("Other.Lib.Thing", "T.cs", "1 1", package="Other.Lib")

        code, out = self.judge()

        self.assertEqual(code, 1)
        self.assertEqual(
            out[0], "(sem área): nenhuma área de docs/operacao/areas possui `Other.Lib.Thing`"
        )

    def test_a_python_file_outside_the_repository_has_no_area(self) -> None:
        self.classes.append(("p", "x.py", "/elsewhere/language_service/x.py", "1"))

        code, out = self.judge()

        self.assertEqual(code, 1)
        self.assertIn("(sem área)", out[0])


class TreeTests(FloorsTests):
    def setUp(self) -> None:
        super().setUp()
        self.core(LOGGING, "L.cs", "1")

    def test_a_core_project_no_area_owns_fails_naming_it(self) -> None:
        self.write("core/src/Other.Lib/Other.Lib.csproj", "<Project />\n")

        code, out = self.judge()

        self.assertEqual(code, 1)
        self.assertIn("core/src/Other.Lib/: sem área em docs/operacao/areas", out[0])

    def test_a_service_package_no_area_owns_fails_naming_it(self) -> None:
        self.areas((("Serviço", "language_service.app", "80 %", "não", "app"),))
        (self.root / "docs/operacao/areas/language_service.md").unlink()
        self.write("language-service/src/language_service/extra/__init__.py", "")

        code, out = self.judge()

        self.assertEqual(code, 1)
        self.assertIn("language-service/src/language_service/extra/: sem área", out[0])

    def test_a_first_level_folder_its_area_does_not_enumerate_fails(self) -> None:
        self.write("core/src/Core.Platform/Core.Platform.csproj", "<Project />\n")
        self.write("core/src/Core.Platform/Keys/K.cs", "namespace Core.Platform.Keys;\n")

        code, out = self.judge()

        self.assertEqual(code, 1)
        self.assertIn("core/src/Core.Platform/Keys/: sem arquivo em docs/operacao/areas", out[0])

    def test_a_folder_its_area_enumerates_after_absorbs_passes(self) -> None:
        self.areas((("Plataforma", "Core.Platform", "80 %", "não", "Absorve: `Keys`"),))
        self.write("core/src/Core.Platform/Core.Platform.csproj", "<Project />\n")
        self.write("core/src/Core.Platform/Keys/K.cs", "namespace Core.Platform.Keys;\n")

        code, _ = self.judge()

        self.assertEqual(code, 0)

    def test_a_folder_with_an_area_of_its_own_passes(self) -> None:
        self.write("core/src/Core.Platform/Core.Platform.csproj", "<Project />\n")
        self.write("core/src/Core.Platform/Logging/F.cs", "namespace Core.Platform.Logging;\n")

        code, _ = self.judge()

        self.assertEqual(code, 0)

    def test_build_output_and_folders_without_source_are_not_judged(self) -> None:
        self.write("core/src/Core.Platform/Core.Platform.csproj", "<Project />\n")
        self.write("core/src/Core.Platform/obj/G.cs", "namespace Core.Platform;\n")
        self.write("core/src/Core.Platform/bin/H.cs", "namespace Core.Platform;\n")
        self.write("core/src/Core.Platform/Assets/a.json", "{}\n")

        code, _ = self.judge()

        self.assertEqual(code, 0)

    def test_folders_without_a_project_or_package_file_are_not_judged(self) -> None:
        self.write("core/src/Loose/L.cs", "namespace Loose;\n")
        self.write("language-service/src/loose/m.py", "")

        code, _ = self.judge()

        self.assertEqual(code, 0)

    def test_a_name_enumerated_after_absorbs_that_is_gone_fails(self) -> None:
        self.areas((("Plataforma", "Core.Platform", "80 %", "não", "Absorve: `Gone`"),))

        code, out = self.judge()

        self.assertEqual(code, 1)
        self.assertIn("Core.Platform.md: `Gone` em `Absorve:` e não existe mais", out[0])

    def test_a_service_module_its_area_does_not_enumerate_fails(self) -> None:
        self.write("language-service/src/language_service/__init__.py", "")
        self.write("language-service/src/language_service/extra.py", "")

        code, out = self.judge()

        self.assertEqual(code, 1)
        self.assertIn("language_service/extra.py: sem arquivo em docs/operacao/areas", out[0])

    def test_a_namespace_outside_the_area_of_its_folder_fails_naming_the_file(self) -> None:
        self.areas((("Plataforma", "Core.Platform", "80 %", "não", "Absorve: `Keys`"),))
        self.write("core/src/Core.Platform/Core.Platform.csproj", "<Project />\n")
        self.write("core/src/Core.Platform/Keys/K.cs", "namespace Core.Platform.Logging;\n")

        code, out = self.judge()

        self.assertEqual(code, 1)
        self.assertTrue([line for line in out if "core/src/Core.Platform/Keys/K.cs" in line])


class RefusalTests(FloorsTests):
    def test_no_report_read_fails_instead_of_passing_empty(self) -> None:
        merged = self.write(MERGED, self.merged())
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            code = floors.main([str(merged)], self.root)

        self.assertEqual(code, 1)
        self.assertIn("não passa vazio", out.getvalue())

    def test_a_report_read_that_does_not_parse_fails(self) -> None:
        self.core(LOGGING, "L.cs", "1")
        broken = self.write(".verify-code/core/b.cobertura.xml", "<coverage><packages")

        code, out = self.judge(str(broken))

        self.assertEqual(code, 1)
        self.assertTrue(out[0].startswith("relatório de cobertura ilegível:"))

    def test_a_merged_report_that_is_missing_fails(self) -> None:
        leg = self.write(LEG, "<coverage/>\n")
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            code = floors.main([str(self.root / "nada.xml"), str(leg)], self.root)

        self.assertEqual(code, 1)
        self.assertIn("relatório de cobertura ilegível:", out.getvalue())

    def test_a_merged_report_without_any_line_fails(self) -> None:
        code, out = self.judge()

        self.assertEqual(code, 1)
        self.assertIn("nenhuma linha medida", out[0])

    def test_an_area_file_that_does_not_read_fails_naming_it(self) -> None:
        self.write("docs/operacao/areas/Core.Platform.md", "sem título\n")
        self.core(LOGGING, "L.cs", "1")

        code, out = self.judge()

        self.assertEqual(code, 1)
        self.assertIn("Core.Platform.md:1: falta o título", out[0])

    def test_the_verdict_goes_to_the_job_summary_the_ci_names(self) -> None:
        summary = self.write("summary.md", "antes\n")
        os.environ[common.SUMMARY] = str(summary)
        self.core(LOGGING, "L.cs", "1 0")

        self.judge()

        written = summary.read_text(encoding="utf-8")
        self.assertTrue(written.startswith("antes\n### Pisos de cobertura\n"))
        self.assertIn("\n- Registro do núcleo: medido 50,0 %, abaixo do piso de 90 %", written)


if __name__ == "__main__":
    unittest.main()


class MisplacedTests(FloorsTests):
    """The file whose namespace falls outside its folder's area is named even when judging stops."""

    FILE = "core/src/Core.Platform/Keys/K.cs"

    def setUp(self) -> None:
        super().setUp()
        self.areas((("Plataforma", "Core.Platform", "80 %", "não", "Absorve: `Keys`"),))
        self.write("core/src/Core.Platform/Core.Platform.csproj", "<Project />\n")
        self.write(self.FILE, "namespace Core.Platform.Logging;\n")

    def named(self, code: int, out: list[str]) -> None:
        self.assertEqual(code, 1)
        self.assertTrue([line for line in out if line.startswith(self.FILE)])

    def test_without_any_report(self) -> None:
        merged = self.write(MERGED, self.merged())
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            code = floors.main([str(merged)], self.root)

        self.named(code, out.getvalue().splitlines())

    def test_with_a_report_that_does_not_parse(self) -> None:
        broken = self.write(".verify-code/core/b.cobertura.xml", "<coverage><packages")

        self.named(*self.judge(str(broken)))

    def test_with_a_merged_report_without_lines(self) -> None:
        self.named(*self.judge())
