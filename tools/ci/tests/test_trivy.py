"""tools/ci/trivy.sh: what it asks of trivy and how it judges the two passes, by a fake trivy."""

from __future__ import annotations

import os
import shutil
import tempfile
import unittest
from datetime import date, timedelta
from pathlib import Path

from . import support

SCRIPT = "trivy.sh"
IGNORE = ".trivyignore.yaml"
TODAY = date(2050, 6, 15)


class ScanCase(unittest.TestCase):
    """A repository and a fake trivy that exits as told and records each call."""

    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        root = Path(self._tmp.name)
        self.repo = root / "repo"
        self.repo.mkdir()
        (self.repo / IGNORE).write_text("# nenhum risco aceito\n", encoding="utf-8")
        self.tools = root / "bin"
        self.tools.mkdir()
        self.record = root / "calls"

    def on_day(self, day: date) -> None:
        """The script reads today from `date -u`: a fake one keeps the test off midnight UTC."""
        fake = self.tools / "date"
        fake.write_text(f"#!/usr/bin/env bash\necho {day.isoformat()}\n", newline="\n")
        fake.chmod(0o755)

    def scan(
        self, *exits: int, args: tuple[str, ...] = ()
    ) -> tuple[int, list[str], list[list[str]]]:
        """Runs the script with ``args`` and a trivy that exits with ``exits`` in turn, recording
        each call."""
        fake = self.tools / "trivy"
        codes = " ".join(map(str, exits))
        fake.write_text(
            "#!/usr/bin/env bash\n"
            f'record="{self.record.as_posix()}"\n'
            '{ printf "%s\\n" "$@"; echo "--"; } >> "$record"\n'
            f"codes=({codes})\n"
            'calls=$(grep -c "^--$" "$record")\n'
            'exit "${codes[$((calls - 1))]}"\n',
            encoding="utf-8",
            newline="\n",
        )
        fake.chmod(0o755)
        env = {**os.environ, "PATH": f"{self.tools}{os.pathsep}{os.environ['PATH']}"}
        code, lines = support.run(SCRIPT, self.repo, *args, env=env)
        calls: list[list[str]] = []
        if self.record.exists():
            text = self.record.read_text(encoding="utf-8")
            calls = [call.splitlines() for call in text.split("--\n") if call]
        return code, lines, calls


class TrivyTests(ScanCase):
    def test_a_clean_tree_passes_after_both_passes(self) -> None:
        code, lines, calls = self.scan(0, 0)

        self.assertEqual(code, 0, lines)
        self.assertEqual(len(calls), 2)
        self.assertIn("nenhum achado do trivy em aberto", lines)

    def test_the_first_pass_reads_vulnerabilities_at_every_severity(self) -> None:
        _, _, calls = self.scan(0, 0)

        first = calls[0]
        self.assertEqual(first[first.index("--scanners") + 1], "vuln")
        self.assertNotIn("--severity", first)
        self.assertIn("--include-dev-deps", first)
        self.assertNotIn("--ignore-unfixed", first)

    def test_the_second_pass_reads_secrets_and_misconfiguration_at_high_and_critical(self) -> None:
        _, _, calls = self.scan(0, 0)

        second = calls[1]
        self.assertEqual(second[second.index("--scanners") + 1], "secret,misconfig")
        self.assertEqual(second[second.index("--severity") + 1], "HIGH,CRITICAL")

    def test_both_passes_read_the_accepted_risks_and_list_them(self) -> None:
        _, _, calls = self.scan(0, 0)

        for call in calls:
            with self.subTest(scanners=call[call.index("--scanners") + 1]):
                self.assertEqual(call[0], "fs")
                self.assertEqual(call[call.index("--ignorefile") + 1], IGNORE)
                self.assertIn("--show-suppressed", call)
                self.assertEqual(call[call.index("--exit-code") + 1], "1")
                self.assertEqual(call[-1], ".")

    def test_nothing_leaves_the_machine_but_the_database_download(self) -> None:
        _, _, calls = self.scan(0, 0)

        for call in calls:
            with self.subTest(scanners=call[call.index("--scanners") + 1]):
                self.assertIn("--disable-telemetry", call)
                self.assertIn("--skip-version-check", call)

    def test_build_output_and_virtual_environments_are_skipped(self) -> None:
        _, _, calls = self.scan(0, 0)

        for call in calls:
            skipped = {call[i + 1] for i, arg in enumerate(call) if arg == "--skip-dirs"}
            self.assertEqual(skipped, {".verify-code", "**/.venv", "**/bin", "**/obj"})

    def test_a_vulnerable_lock_fails_and_the_second_pass_still_runs(self) -> None:
        code, lines, calls = self.scan(1, 0)

        self.assertEqual(code, 1)
        self.assertEqual(len(calls), 2)
        self.assertIn("dependência vulnerável sem risco aceito, ou o trivy falhou (saída 1)", lines)
        self.assertNotIn("nenhum achado do trivy em aberto", lines)

    def test_a_secret_or_misconfiguration_fails(self) -> None:
        code, lines, _ = self.scan(0, 1)

        self.assertEqual(code, 1)
        expected = "segredo ou configuração HIGH/CRITICAL sem risco aceito, ou o trivy falhou"
        self.assertIn(f"{expected} (saída 1)", lines)

    def test_a_trivy_that_breaks_fails_with_its_exit_code(self) -> None:
        code, lines, _ = self.scan(0, 2)

        self.assertEqual(code, 1)
        self.assertTrue(any(line.endswith("(saída 2)") for line in lines), lines)

    def test_a_missing_accepted_risks_file_fails_before_any_scan(self) -> None:
        (self.repo / IGNORE).unlink()

        code, lines, calls = self.scan(0, 0)

        self.assertEqual(code, 1)
        self.assertEqual(calls, [])
        self.assertIn(f"falta {IGNORE}, com os riscos aceitos e o prazo de cada um", lines)

    def test_a_trivy_configuration_file_fails_before_any_scan(self) -> None:
        for name in ("trivy.yaml", "trivy-secret.yaml"):
            with self.subTest(file=name):
                self.record.unlink(missing_ok=True)
                config = self.repo / name
                config.write_text("zqx: ZQX-MARKER-7731\n", encoding="utf-8")

                code, lines, calls = self.scan(0, 0)
                config.unlink()

                self.assertEqual(code, 1, lines)
                self.assertEqual(calls, [])
                self.assertIn(f"{name} não entra: o trivy só lê exceção de {IGNORE}", lines)

    def test_an_ignore_comment_outside_the_accepted_risks_fails_before_any_scan(self) -> None:
        (self.repo / "zqx").mkdir()
        dockerfile = self.repo / "zqx" / "Dockerfile"
        for tool in ("trivy", "tfsec"):
            with self.subTest(tool=tool):
                comment = f"# {tool}" + ":ignore:ZQX-0001\n"
                (self.repo / IGNORE).write_text("# nenhum risco\n" + comment, encoding="utf-8")
                dockerfile.unlink(missing_ok=True)
                self.record.unlink(missing_ok=True)
                code, lines, _ = self.scan(0, 0)
                self.assertEqual(code, 0, lines)

                self.record.unlink(missing_ok=True)
                dockerfile.write_text(comment + "FROM zqx\n", encoding="utf-8")

                code, lines, calls = self.scan(0, 0)

                self.assertEqual(code, 1, lines)
                self.assertEqual(calls, [])
                self.assertIn("./zqx/Dockerfile", lines)

    def test_a_search_that_breaks_fails_before_any_scan(self) -> None:
        """grep exits 2 on an error and 1 on no match: only the error stops the scan."""
        fake = self.tools / "grep"
        fake.write_text(
            "#!/usr/bin/env bash\n"
            'case " $* " in *" -rlIE "*) echo "grep: zqx: erro de leitura" >&2; exit 2 ;; esac\n'
            'PATH=${PATH#*:} exec grep "$@"\n',
            encoding="utf-8",
            newline="\n",
        )
        fake.chmod(0o755)

        code, lines, calls = self.scan(0, 0)

        self.assertEqual(code, 1, lines)
        self.assertEqual(calls, [])
        self.assertIn("a busca por comentário trivy:ignore ou tfsec:ignore falhou", lines)

    def test_verify_code_is_skipped_at_the_root_only_as_trivy_skips_it(self) -> None:
        comment = "# trivy" + ":ignore:ZQX-0001\nFROM zqx\n"
        for folder, expected in ((".verify-code", 0), ("zqx/.verify-code", 1)):
            with self.subTest(folder=folder):
                place = self.repo / folder
                place.mkdir(parents=True)
                (place / "Dockerfile").write_text(comment, encoding="utf-8")
                self.record.unlink(missing_ok=True)

                code, lines, _ = self.scan(0, 0)
                shutil.rmtree(self.repo / folder.split("/")[0])

                self.assertEqual(code, expected, lines)
                if expected:
                    self.assertIn(f"./{folder}/Dockerfile", lines)


REASON = "marcador sintético do teste"
STATEMENT = f"    statement: {REASON}\n"
NOT_PLAIN = "o risco CVE-0000-00001 não traz statement como texto simples de uma linha"
NOT_EXACT = "não traz um caminho exato"
OUT_OF_FORMAT = "linha fora do formato"
BAD_DATE = "o risco CVE-0000-00001 tem expired_at fora do formato AAAA-MM-DD"
ENTRY = """vulnerabilities:
  - id: CVE-0000-00001
    paths: ["core/src/Zqx/packages.lock.json"]
    expired_at: 2099-01-01
    statement: marcador sintético do teste
secrets:
  - id: github-pat
    paths:
      - zqx/a.txt
      - zqx/b.txt
    expired_at: 2099-01-02
    statement: outro marcador sintético
"""


class AcceptedRisksTests(ScanCase):
    """Trivy takes an entry without deadline, reason or path, in any YAML form; the script
    accepts only one closed form with all four fields and refuses any other first."""

    def accept(self, text: str) -> tuple[int, list[str], list[list[str]]]:
        (self.repo / IGNORE).write_text(text, encoding="utf-8", newline="\n")
        return self.scan(0, 0)

    def test_every_accepted_risk_is_listed_with_path_deadline_and_reason(self) -> None:
        code, lines, _ = self.accept(ENTRY)

        self.assertEqual(code, 0, lines)
        self.assertIn(f"riscos aceitos em {IGNORE}: 2", lines)
        self.assertIn(
            "  CVE-0000-00001 em core/src/Zqx/packages.lock.json, até 2099-01-01:"
            " marcador sintético do teste",
            lines,
        )
        self.assertIn(
            "  github-pat em zqx/a.txt, zqx/b.txt, até 2099-01-02: outro marcador sintético", lines
        )

    def test_an_entry_missing_a_field_fails_before_any_scan(self) -> None:
        for field in ("paths", "expired_at", "statement"):
            with self.subTest(field=field):
                text = "\n".join(
                    line for line in ENTRY.splitlines() if not line.startswith(f"    {field}:")
                )
                if field == "paths":
                    text = text.replace("      - zqx/a.txt\n      - zqx/b.txt\n", "")
                    text = text.replace("    paths:\n", "")
                self.record.unlink(missing_ok=True)

                code, lines, calls = self.accept(text + "\n")

                self.assertEqual(code, 1)
                self.assertEqual(calls, [])
                self.assertTrue(
                    any(line.endswith(f"o risco CVE-0000-00001 não tem {field}") for line in lines),
                    lines,
                )

    def test_an_entry_with_an_empty_field_fails(self) -> None:
        code, lines, calls = self.accept(ENTRY.replace("marcador sintético do teste", ""))

        self.assertEqual(code, 1)
        self.assertEqual(calls, [])
        self.assertTrue(any(line.endswith("não tem statement") for line in lines), lines)

    def test_an_entry_with_only_an_id_fails(self) -> None:
        code, lines, calls = self.accept("misconfigurations:\n  - id: DS-0002\n")

        self.assertEqual(code, 1)
        self.assertEqual(calls, [])
        expected = "todo risco aceito em .trivyignore.yaml tem id, paths, expired_at e statement"
        self.assertIn(f"{expected}, e nada mais", lines)

    def test_an_unknown_key_or_section_fails(self) -> None:
        for text in (
            ENTRY.replace("    statement:", "    purls: [x]\n    statement:", 1),
            ENTRY + "licenses:\n  - id: GPL-3.0\n",
        ):
            with self.subTest(text=text[-40:]):
                self.record.unlink(missing_ok=True)

                code, lines, calls = self.accept(text)

                self.assertEqual(code, 1)
                self.assertEqual(calls, [])
                self.assertTrue(
                    any(
                        "chave desconhecida" in line or "seção desconhecida" in line
                        for line in lines
                    ),
                    lines,
                )

    def refused(self, reason: str, cases: dict[str, str]) -> None:
        """Each case fails before any scan, on a line of the file that names ``reason``."""
        for name, text in cases.items():
            with self.subTest(case=name):
                self.record.unlink(missing_ok=True)

                code, lines, calls = self.accept(text)

                self.assertEqual(code, 1, lines)
                self.assertEqual(calls, [])
                self.assertTrue(
                    any(line.startswith(f"{IGNORE}:") and reason in line for line in lines), lines
                )

    def test_only_the_block_form_is_accepted(self) -> None:
        """Trivy reads flow YAML and quoted keys too; the script would not see their fields."""
        self.refused(
            OUT_OF_FORMAT,
            {
                "flow entry": "misconfigurations:\n  - {id: DS-0002}\n",
                "flow section": "misconfigurations: [{id: DS-0002}]\n",
                "quoted key": 'misconfigurations:\n  - "id": DS-0002\n',
                "item outside paths": ENTRY.replace(
                    "    statement: marcador sintético do teste\n",
                    "    statement: marcador sintético do teste\n      - zqx/c.txt\n",
                ),
                "entry before a section": "  - id: DS-0002\n" + ENTRY,
            },
        )

    def test_a_null_or_empty_value_counts_as_missing(self) -> None:
        self.refused(
            NOT_PLAIN,
            {f"statement {value}": ENTRY.replace(REASON, value) for value in ('""', "''")},
        )
        self.refused(
            "o risco CVE-0000-00001 não tem statement",
            {f"statement {value}": ENTRY.replace(REASON, value) for value in ("~", "null")},
        )
        self.refused(
            "o risco CVE-0000-00001 não tem expired_at",
            {"expired_at null": ENTRY.replace("2099-01-01", "null")},
        )
        self.refused(
            "o risco CVE-0000-00001 não tem paths",
            {"paths []": ENTRY.replace('["core/src/Zqx/packages.lock.json"]', "[]")},
        )
        self.refused(
            "o risco github-pat não tem paths",
            {"paths without items": ENTRY.replace("      - zqx/a.txt\n      - zqx/b.txt\n", "")},
        )
        self.refused(
            f"o risco github-pat {NOT_EXACT}",
            {"empty item": ENTRY.replace("      - zqx/b.txt", '      - ""')},
        )

    def test_the_deadline_is_a_date_and_the_path_is_exact(self) -> None:
        self.refused(BAD_DATE, {"deadline": ENTRY.replace("2099-01-01", "amanhã")})
        self.refused(
            f"{NOT_EXACT}: **",
            {"wildcard": ENTRY.replace("core/src/Zqx/packages.lock.json", "**")},
        )

    def test_a_value_yaml_reads_as_more_than_one_plain_line_fails(self) -> None:
        """A block scalar or an open quote would swallow the next keys into the reason."""
        swallowed = "    paths:\n      - Dockerfile\n    expired_at: 2000-01-01\n"
        cases = {
            f"statement {value}": ENTRY.replace(REASON, value, 1)
            for value in ("|", ">-", "&s zqx", "!!str zqx", "*n", '"" # zqx', "a: b", "a #b")
        }
        cases["block scalar"] = ENTRY.replace(
            STATEMENT, "    statement: |\n  " + swallowed.replace("\n    ", "\n      ")
        )
        cases["open quote"] = ENTRY.replace(STATEMENT, '    statement: "zqx\n' + swallowed)
        self.refused(NOT_PLAIN, cases)
        self.refused(
            "o risco CVE-0000-00001 não tem statement",
            {"statement NULL": ENTRY.replace(REASON, "NULL", 1)},
        )
        self.refused(
            f"{OUT_OF_FORMAT}:     expired_at:2099",
            {
                "key without space": ENTRY.replace(
                    "    expired_at: 2099-01-01", "    expired_at:2099"
                )
            },
        )
        self.refused(
            f"{OUT_OF_FORMAT}:      expired_at",
            {
                "other indentation": ENTRY.replace(
                    "    expired_at: 2099-01-01", "     expired_at: 2099-01-01"
                )
            },
        )
        self.refused(
            "linha com tab",
            {"tab": ENTRY.replace("    expired_at: 2099-01-01", "    expired_at:\t2099-01-01")},
        )
        self.refused(
            "o risco CVE-0000-00001 repete statement",
            {"repeated key": ENTRY.replace(STATEMENT, STATEMENT * 2)},
        )

    def test_a_path_is_exact_and_never_null(self) -> None:
        self.refused(
            f"o risco CVE-0000-00001 {NOT_EXACT}",
            {
                value: ENTRY.replace('"core/src/Zqx/packages.lock.json"', value)
                for value in ("Null", "!!null", "[A-Z]ockerfile", "{Dockerfile,zqx}", "Dockerfil?")
            },
        )
        self.refused(
            f"o risco github-pat {NOT_EXACT}: !!null",
            {"item !!null": ENTRY.replace("      - zqx/b.txt", "      - !!null")},
        )

    def test_a_line_break_awk_does_not_see_fails(self) -> None:
        """YAML also breaks a line at a lone CR, NEL, LS and PS: a comment could hide an entry,
        and `...` could end the document before the deadline."""
        marks = (("CR", "\r"), ("NEL", "\u0085"), ("LS", "\u2028"), ("PS", "\u2029"))
        hidden = {name: ENTRY + "  # zqx" + mark + "  - id: DS-0002\n" for name, mark in marks}
        cut = {
            f"{name} cut": ENTRY.replace(STATEMENT, "    statement: zqx" + mark + "...\n")
            for name, mark in marks
        }
        self.refused("linha com quebra que só o YAML vê (CR, NEL, LS ou PS)", hidden | cut)

    def test_a_crlf_file_and_a_comment_between_keys_are_accepted(self) -> None:
        text = ENTRY.replace(
            "    expired_at: 2099-01-01\n", "    # zqx\n    expired_at: 2099-01-01\n"
        )

        code, lines, _ = self.accept(text.replace("\n", "\r\n"))

        self.assertEqual(code, 0, lines)

    def test_a_comment_after_a_value_or_an_id_or_date_out_of_format_fails(self) -> None:
        self.refused(
            "o risco tem id fora do formato",
            {
                "comment after id": ENTRY.replace("id: CVE-0000-00001", "id: CVE-0000-00001 # zqx"),
                "quoted id": ENTRY.replace("id: CVE-0000-00001", 'id: "CVE-0000-00001"'),
            },
        )
        self.refused(
            BAD_DATE,
            {
                "short date": ENTRY.replace("2099-01-01", "2099-1-1"),
                "date and more": ENTRY.replace("2099-01-01", "2099-01-01x"),
            },
        )

    def test_an_expired_risk_is_listed_as_expired_and_not_counted(self) -> None:
        code, lines, _ = self.accept(ENTRY.replace("2099-01-01", "2000-01-01"))

        self.assertEqual(code, 0, lines)
        self.assertIn(f"riscos aceitos em {IGNORE}: 1", lines)
        self.assertTrue(
            any(
                line.startswith("  CVE-0000-00001") and "venceu em 2000-01-01" in line
                for line in lines
            ),
            lines,
        )

    def test_a_risk_is_expired_on_its_own_deadline_as_trivy_reads_it(self) -> None:
        """Trivy drops the entry once its date, read as midnight UTC, has passed."""
        self.on_day(TODAY)
        today = TODAY.isoformat()

        code, lines, _ = self.accept(ENTRY.replace("2099-01-01", today))

        self.assertEqual(code, 0, lines)
        self.assertIn(f"riscos aceitos em {IGNORE}: 1", lines)
        self.assertIn(
            f"  CVE-0000-00001 em core/src/Zqx/packages.lock.json, venceu em {today}: {REASON}",
            lines,
        )

    def test_a_risk_that_expires_tomorrow_still_applies(self) -> None:
        self.on_day(TODAY)
        tomorrow = (TODAY + timedelta(days=1)).isoformat()

        code, lines, _ = self.accept(ENTRY.replace("2099-01-01", tomorrow))

        self.assertEqual(code, 0, lines)
        self.assertIn(f"riscos aceitos em {IGNORE}: 2", lines)
        self.assertIn(
            f"  CVE-0000-00001 em core/src/Zqx/packages.lock.json, até {tomorrow}: {REASON}", lines
        )

    def test_the_file_of_the_repository_is_valid(self) -> None:
        text = (support.CI.parents[1] / IGNORE).read_text(encoding="utf-8")

        code, lines, calls = self.accept(text)

        self.assertEqual(code, 0, lines)
        self.assertEqual(len(calls), 2)


ART = "artefatos"
IMAGES = ("zqx-banco:dev", "zqx/nucleo:dev")


class ImagesTests(ScanCase):
    """The built images, at night: per image a gate at HIGH and CRITICAL with a fix, then the
    CycloneDX SBOM and the license table as artifacts, which never fail on what they list."""

    def images(self, *exits: int) -> tuple[int, list[str], list[list[str]]]:
        return self.scan(*exits, args=("--images", ART, *IMAGES))

    def test_each_image_gets_a_gate_an_sbom_and_a_license_table_and_no_tree_scan(self) -> None:
        code, lines, calls = self.images(0, 0, 0, 0, 0, 0)

        self.assertEqual(code, 0, lines)
        self.assertEqual(len(calls), 6)
        self.assertEqual([call[0] for call in calls], ["image"] * 6)
        self.assertEqual([call[-1] for call in calls], [IMAGES[0]] * 3 + [IMAGES[1]] * 3)
        self.assertIn("nenhum achado do trivy em aberto", lines)

    def test_the_gate_fails_only_on_high_and_critical_with_a_fix_and_reads_the_risks(self) -> None:
        _, _, calls = self.images(0, 0, 0, 0, 0, 0)

        for gate in (calls[0], calls[3]):
            self.assertEqual(gate[gate.index("--scanners") + 1], "vuln")
            self.assertEqual(gate[gate.index("--severity") + 1], "HIGH,CRITICAL")
            self.assertIn("--ignore-unfixed", gate)
            self.assertEqual(gate[gate.index("--ignorefile") + 1], IGNORE)
            self.assertIn("--show-suppressed", gate)
            self.assertEqual(gate[gate.index("--exit-code") + 1], "1")

    def test_the_sbom_is_cyclonedx_and_the_licenses_a_table_in_the_artifact_folder(self) -> None:
        _, _, calls = self.images(0, 0, 0, 0, 0, 0)

        sbom, licenses = calls[4], calls[5]
        self.assertEqual(sbom[sbom.index("--format") + 1], "cyclonedx")
        self.assertEqual(sbom[sbom.index("--output") + 1], f"{ART}/zqx-nucleo-dev.cdx.json")
        self.assertEqual(licenses[licenses.index("--scanners") + 1], "license")
        self.assertEqual(licenses[licenses.index("--format") + 1], "table")
        self.assertEqual(
            licenses[licenses.index("--output") + 1], f"{ART}/zqx-nucleo-dev-licencas.txt"
        )
        for call in (sbom, licenses):
            self.assertNotIn("--exit-code", call)
        self.assertTrue((self.repo / ART).is_dir())

    def test_nothing_leaves_the_machine_and_no_folder_of_the_image_is_skipped(self) -> None:
        _, _, calls = self.images(0, 0, 0, 0, 0, 0)

        for call in calls:
            self.assertIn("--disable-telemetry", call)
            self.assertIn("--skip-version-check", call)
            self.assertNotIn("--skip-dirs", call)

    def test_a_vulnerable_image_fails_and_every_image_still_gets_its_artifacts(self) -> None:
        code, lines, calls = self.images(1, 0, 0, 0, 0, 0)

        self.assertEqual(code, 1)
        self.assertEqual(len(calls), 6)
        self.assertIn(
            f"{IMAGES[0]}: vulnerabilidade HIGH/CRITICAL com correção sem risco aceito,"
            " ou o trivy falhou (saída 1)",
            lines,
        )
        self.assertNotIn("nenhum achado do trivy em aberto", lines)

    def test_an_artifact_trivy_could_not_write_fails(self) -> None:
        for index, kind in ((1, "o SBOM"), (2, "a tabela de licenças")):
            with self.subTest(artifact=kind):
                self.record.unlink(missing_ok=True)
                exits = [0] * 6
                exits[index] = 2

                code, lines, _ = self.images(*exits)

                self.assertEqual(code, 1)
                self.assertIn(f"{IMAGES[0]}: o trivy não gerou {kind} (saída 2)", lines)

    def test_the_accepted_risks_are_checked_before_any_image(self) -> None:
        (self.repo / IGNORE).unlink()

        code, _, calls = self.images(0, 0, 0, 0, 0, 0)

        self.assertEqual(code, 1)
        self.assertEqual(calls, [])

    def test_a_malformed_accepted_risk_or_an_inline_ignore_fails_before_any_image(self) -> None:
        dockerfile = self.repo / "Dockerfile"
        for ignore, comment in (
            (ENTRY.replace("    statement: marcador sintético do teste\n", ""), ""),
            (ENTRY, "# trivy" + ":ignore:ZQX-0001\n"),
        ):
            with self.subTest(inline=bool(comment)):
                (self.repo / IGNORE).write_text(ignore, encoding="utf-8", newline="\n")
                dockerfile.write_text(comment + "FROM zqx\n", encoding="utf-8")
                self.record.unlink(missing_ok=True)

                code, lines, calls = self.images(0, 0, 0, 0, 0, 0)

                self.assertEqual(code, 1, lines)
                self.assertEqual(calls, [])

    def test_no_image_or_no_folder_fails_before_any_scan(self) -> None:
        for args in (("--images",), ("--images", ART), ("--zqx",)):
            with self.subTest(args=args):
                code, lines, calls = self.scan(0, args=args)

                self.assertEqual(code, 1)
                self.assertIn("uso: trivy.sh [--images <pasta> <imagem>...]", lines)
                self.assertEqual(calls, [])


if __name__ == "__main__":
    unittest.main()
