"""Tests for the offline_start step, with a fake runner in place of docker, git and dotnet."""

from __future__ import annotations

import tempfile
import unittest
from collections.abc import Callable, Mapping, Sequence
from dataclasses import dataclass, field
from pathlib import Path

from ci import offline_start, package
from ci.shared import offline_containers as containers
from ci.shared.common import OUTPUT_DIRECTORY, CommandOutcome, Context, StepResult

from . import fakes

START_SCRIPT = fakes.CI / "offline-start" / "start.sh"
RUNNER_DOCKERFILE = fakes.CI / "offline-start" / "start.Dockerfile"
INSTALLED = "strace=6.8-0ubuntu2.1\nopenssl=3.0.13-0ubuntu3.21\n"
SHOWN = "pacotes da imagem de partida: strace=6.8-0ubuntu2.1 openssl=3.0.13-0ubuntu3.21"
WORKFLOW = fakes.CI.parents[1] / ".github" / "workflows" / "verify-code.yml"
LISTENING = (
    "2026-01-01T00:00:00.000Z INFO  Microsoft.Hosting.Lifetime[14] "
    "Now listening on: https://127.0.0.1:5000 address=https://127.0.0.1:5000\n"
)
VERSIONS = (
    "2026-01-01T00:00:00.000Z INFO  Core.Host[200] Versões em execução SchemaVersion=2 "
    "ModelVersion=<absent> LanguageServiceVersion=0.1.0 ContractVersion=1 CoreVersion=0.1.0\n"
)
BIND = (
    'bind(173, {sa_family=AF_INET, sin_port=htons(5000), sin_addr=inet_addr("127.0.0.1")}, 16) = 0'
)
DATABASE_CONNECTION = (
    'connect(137, {sa_family=AF_INET, sin_port=htons(5432), sin_addr=inet_addr("127.0.0.1")}, 16)'
    " = -1 EINPROGRESS (Operation now in progress)"
)
EXTERNAL = (
    'connect(9, {sa_family=AF_INET, sin_port=htons(443), sin_addr=inet_addr("192.0.2.7")}, 16) = -1'
)
QUERY = (
    'sendto(9, "\\1", 1, 0, {sa_family=AF_INET, sin_port=htons(53), '
    'sin_addr=inet_addr("192.0.2.53")}, 16) = 1'
)
FAILURE = CommandOutcome(False, "ZQX-MARKER-3318 failed", 1)
COMMIT = "a" * 40
NOT_MEASURED = "o tempo da subida não foi medido: result.txt sem `ready_ms`"
STALLED_BUILD = (
    "#4 [1/2] FROM docker.io/library/python:3.12-slim-bookworm\n"
    "#4 DONE 2.1s\n"
    "#5 [2/2] RUN set -eux; apt-get -o Acquire::Retries=3 update\n"
    "#5 31.0 Err:1 http://deb.debian.org/debian bookworm InRelease\n"
    "'docker' passou de 300 s e foi interrompido"
)
NOT_READY = "a partida não chegou à linha de pronto (`Now listening on`)"


def traced(*calls: str, process: str = "Core.Host") -> str:
    """The calls as the trace of one process, one per line."""
    return "".join(f"13<{process}> {call}\n" for call in calls)


def codes(migrate: int = 0, serve: int = 0, ready: str = "yes", ready_ms: int | str = 1800) -> str:
    return f"migrate={migrate}\nserve={serve}\nready={ready}\nready_ms={ready_ms}\n"


def evidence(**changes: str) -> dict[str, str]:
    """The files a host that migrated and served leaves, with the ``changes`` over them."""
    files = {
        "interfaces.txt": "lo\n",
        "migrate.log": "Esquema migrado até a versão 2\n",
        "migrate.strace": traced(DATABASE_CONNECTION),
        "serve.log": VERSIONS + LISTENING,
        "serve.strace": traced(BIND, DATABASE_CONNECTION),
        "result.txt": codes(),
    }
    return files | changes


@dataclass
class DockerRunner:
    """Answers docker, git and dotnet as they would; the container's /trace holds ``files``."""

    files: Mapping[str, str]
    failing: str = ""
    breaks: Callable[[Sequence[str]], bool] = lambda command: False
    commands: list[list[str]] = field(default_factory=list[list[str]])

    stalled: str = ""
    limits: list[tuple[str, float]] = field(default_factory=list[tuple[str, float]])

    def __call__(
        self, command: Sequence[str], cwd: Path, seconds: float | None = None
    ) -> CommandOutcome:
        self.commands.append(list(command))
        if seconds is not None:
            self.limits.append((command[1], seconds))
        if self.stalled and self.stalled in command:
            return CommandOutcome(False, STALLED_BUILD, cut=True)
        if self.failing in command or self.breaks(command):
            return FAILURE
        if command[:2] == ["git", "rev-parse"]:
            return CommandOutcome(True, COMMIT + "\n")
        if "dpkg-query" in command:
            return CommandOutcome(True, INSTALLED)
        if "publish" in command:
            output = Path(command[command.index("--output") + 1])
            (output / package.executable(containers.SYSTEM)).write_bytes(b"host")
            (output / package.SETTINGS_FILE).write_bytes(b"{}")
        if command[:2] == ["docker", "cp"] and command[-2].endswith(":/trace/."):
            for name, content in self.files.items():
                (Path(command[-1]) / name).write_text(content, encoding="utf-8")
        return fakes.SUCCESS

    def docker(self, *verbs: str) -> list[list[str]]:
        """The docker commands recorded so far that begin with ``verbs``."""
        size = len(verbs)
        return [c for c in self.commands if c[0] == "docker" and tuple(c[1 : 1 + size]) == verbs]

    def position(self, *verbs: str) -> int:
        """Where in the order of commands the first docker command with ``verbs`` was given."""
        return self.commands.index(self.docker(*verbs)[0])


class OfflineStartTests(unittest.TestCase):
    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        self.root = Path(self._tmp.name)
        fakes.write(self.root, package.PROJECT, "<Project />\n")

    def run_step(self, runner: DockerRunner) -> StepResult:
        output = self.root / OUTPUT_DIRECTORY
        return offline_start.run(Context(self.root, output, runner, run_for=runner))

    def fails_with(self, **changes: str) -> tuple[str, ...]:
        """The details of the step when the container leaves the evidence with ``changes``."""
        result = self.run_step(DockerRunner(evidence(**changes)))
        self.assertFalse(result.ok)
        return result.details

    def test_a_start_that_serves_with_everything_present_and_stays_on_the_loopback_passes(
        self,
    ) -> None:
        result = self.run_step(DockerRunner(evidence()))

        self.assertTrue(result.ok, result.details)
        self.assertIn("banco, pasta e serviço de pé", result.details[0])
        self.assertIn("connect 127.0.0.1:5432", result.details[1])

    def test_the_start_time_is_shown_when_the_step_passes(self) -> None:
        result = self.run_step(DockerRunner(evidence()))

        self.assertIn(
            "subida sem rede: 1,8 s do início do host até o pronto (limite de 7 s)",
            result.details,
        )

    def test_a_start_above_the_limit_fails_with_the_measured_time_in_the_message(self) -> None:
        details = self.fails_with(**{"result.txt": codes(ready_ms=7100)})

        self.assertEqual(details[0], "a subida sem rede levou 7,1 s, acima do limite de 7 s")

    def test_a_start_of_exactly_the_limit_passes(self) -> None:
        result = self.run_step(DockerRunner(evidence(**{"result.txt": codes(ready_ms=7000)})))

        self.assertTrue(result.ok, result.details)

    def test_a_start_just_below_the_limit_passes(self) -> None:
        result = self.run_step(DockerRunner(evidence(**{"result.txt": codes(ready_ms=6999)})))

        self.assertTrue(result.ok, result.details)

    def test_a_start_that_took_the_whole_wait_is_named_with_its_time(self) -> None:
        details = self.fails_with(**{"result.txt": codes(ready_ms=120_000)})

        self.assertIn("a subida sem rede levou 120,0 s, acima do limite de 7 s", details)

    def test_a_ready_start_without_a_measured_time_fails(self) -> None:
        details = self.fails_with(**{"result.txt": "migrate=0\nserve=0\nready=yes\n"})

        self.assertEqual(details[0], NOT_MEASURED)

    def test_a_time_that_is_not_a_number_fails_as_not_measured(self) -> None:
        details = self.fails_with(**{"result.txt": codes(ready_ms="muito")})

        self.assertEqual(details[0], NOT_MEASURED)

    def test_a_slow_start_that_never_got_ready_is_not_reported_twice(self) -> None:
        details = self.fails_with(**{"result.txt": codes(ready="no", ready_ms=120_000)})

        self.assertEqual([d for d in details if "subida sem rede" in d], [])

    def test_the_script_keeps_waiting_up_to_120_seconds_and_records_the_time(self) -> None:
        script = START_SCRIPT.read_text(encoding="utf-8")

        self.assertIn("READY_SECONDS=${READY_SECONDS:-120}", script)
        self.assertIn("ready_ms=%s", script)

    def test_the_script_gives_the_host_a_throwaway_key_in_files_open_to_its_user_alone(
        self,
    ) -> None:
        script = START_SCRIPT.read_text(encoding="utf-8")

        self.assertIn("umask 077 && mktemp -d /tmp/custody.", script)
        self.assertIn("head -c 32 /dev/urandom | base64", script)
        self.assertIn('export CDG_MasterKey__File="$custody/key"', script)
        self.assertIn('CDG_MasterKey__LabelsFile="$custody/labels"', script)
        self.assertIn('CDG_MasterKey__EpochsFile="$custody/epochs"', script)

    def test_the_script_gives_the_host_a_throwaway_certificate_beside_the_key(self) -> None:
        script = START_SCRIPT.read_text(encoding="utf-8")

        self.assertIn('-keyout "$custody/tls.key" -out "$custody/tls.crt"', script)
        self.assertIn('export CDG_Tls__CertificateFile="$custody/tls.crt"', script)
        self.assertIn('CDG_Tls__KeyFile="$custody/tls.key"', script)
        self.assertIn("Now listening on: https://127.0.0.1:", script)

    def test_the_script_gives_the_host_a_folder_with_a_server_log_file(self) -> None:
        script = START_SCRIPT.read_text(encoding="utf-8")

        self.assertIn(': > "$custody/serverlog/postgresql.csv"', script)
        self.assertIn('chmod 555 "$custody/serverlog"', script)
        self.assertIn('export CDG_Audit__ServerLogDirectory="$custody/serverlog"', script)
        self.assertIn("CDG_Audit__CompareInterval=01:00:00", script)

    def test_the_script_gives_the_host_the_limits_of_a_grant(self) -> None:
        script = START_SCRIPT.read_text(encoding="utf-8")

        self.assertIn("CDG_Grants__MaximumDays=90 CDG_Grants__NoticeLead=7", script)

    def test_the_script_gives_the_host_how_long_a_draft_lasts(self) -> None:
        script = START_SCRIPT.read_text(encoding="utf-8")

        self.assertIn("CDG_Annotation__DraftLifetime=7.00:00:00", script)

    def test_the_script_gives_the_host_the_limits_of_the_small_slice(self) -> None:
        script = START_SCRIPT.read_text(encoding="utf-8")

        self.assertIn("CDG_Metrics__SmallSliceLimits=", script)

    def test_the_script_gives_the_host_the_folder_of_the_taxonomies(self) -> None:
        script = START_SCRIPT.read_text(encoding="utf-8")

        self.assertIn('mkdir "$custody/taxonomy"', script)
        self.assertIn('export CDG_Taxonomy__Folder="$custody/taxonomy"', script)

    def test_the_server_has_no_network_and_the_host_joins_its_namespace(self) -> None:
        runner = DockerRunner(evidence())

        self.run_step(runner)

        server = runner.docker("run", "--detach")[0]
        host = runner.docker("create", "--name", containers.HOST)[0]
        self.assertEqual(server[server.index("--network") + 1], "none")
        self.assertEqual(host[host.index("--network") + 1], f"container:{containers.DATABASE}")

    def test_the_folder_reaches_the_host_read_only_from_the_volume_the_build_filled(self) -> None:
        runner = DockerRunner(evidence())

        self.run_step(runner)

        build = runner.docker("create", "--name", containers.BUILD)[0]
        mount = runner.docker("create", "--name", containers.HOST)[0][-2]
        self.assertIn(f"{containers.VOLUME}:/out", build)
        self.assertIn(f"type=volume,src={containers.VOLUME},dst=/work/language-service", mount)
        self.assertTrue(mount.endswith(",readonly"))

    def test_the_server_serves_tls_with_a_pair_made_for_the_run_and_the_host_reads_its_authority(
        self,
    ) -> None:
        runner = DockerRunner(evidence())

        self.run_step(runner)

        server = runner.docker("run", "--detach")[0]
        host = runner.docker("create", "--name", containers.HOST)[0]
        made = runner.position("run", "--rm", "--user", "root")
        self.assertLess(made, runner.position("run", "--detach"))
        self.assertIn(
            f"type=volume,src={containers.TLS_VOLUME},dst=/etc/postgresql/tls,readonly", server
        )
        self.assertIn(f"type=volume,src={containers.TLS_VOLUME},dst=/tls,readonly", host)
        script = START_SCRIPT.read_text(encoding="utf-8")
        self.assertIn("CDG_Database__RootCertificateFile=/tls/root.crt", script)
        self.assertIn("CDG_Database__Host=127.0.0.1:5432", script)
        self.assertIn("subjectAltName=IP:127.0.0.1 ", containers.MAKE_TLS)

    def test_the_build_container_assembles_the_folder_for_the_system_with_the_model(self) -> None:
        runner = DockerRunner(evidence())

        self.run_step(runner)

        script = runner.docker("create", "--name", containers.BUILD)[0][-1]
        self.assertIn(f"--system {containers.SYSTEM} --model {containers.MODEL}", script)

    def test_the_folder_is_assembled_and_the_server_is_up_before_the_host_starts(self) -> None:
        runner = DockerRunner(evidence())

        self.run_step(runner)

        starting = runner.position("start", "--attach", containers.HOST)
        self.assertLess(runner.position("start", "--attach", containers.BUILD), starting)
        self.assertLess(runner.position("exec", containers.DATABASE), starting)

    def test_the_passwords_of_the_server_are_not_in_the_report(self) -> None:
        runner = DockerRunner(evidence(**{"serve.log": "no line\n"}))

        result = self.run_step(runner)

        application = runner.docker("run", "--detach")[0][-2].split("=", 1)[1]
        self.assertNotIn(application, "\n".join(result.details))

    def test_every_run_gets_passwords_of_its_own_and_distinct_ones(self) -> None:
        first, second = containers.Credentials(), containers.Credentials()

        self.assertEqual(len({*vars(first).values(), *vars(second).values()}), 6)

    def test_the_runner_image_installs_its_packages_without_a_version_the_archive_can_drop(
        self,
    ) -> None:
        text = RUNNER_DOCKERFILE.read_text(encoding="utf-8")

        installs = [line for line in text.splitlines() if "apt-get" in line and " install " in line]

        self.assertEqual(len(installs), 1)
        self.assertNotIn("=", installs[0].replace("-o Acquire::Retries=3", ""))

    def test_the_versions_the_runner_image_got_are_shown_when_the_step_passes(self) -> None:
        result = self.run_step(DockerRunner(evidence()))

        self.assertIn(SHOWN, result.details)

    def test_the_versions_are_shown_when_the_step_fails_too(self) -> None:
        details = self.fails_with(**{"serve.log": ""})

        self.assertIn(SHOWN, details)

    def test_versions_that_cannot_be_read_are_said_so_and_do_not_fail_the_step(self) -> None:
        runner = DockerRunner(evidence(), breaks=lambda command: "dpkg-query" in command)

        result = self.run_step(runner)

        self.assertTrue(result.ok, result.details)
        self.assertIn("pacotes da imagem de partida: versões não lidas da imagem", result.details)

    def test_every_container_and_the_volume_are_removed_when_the_step_ends(self) -> None:
        runner = DockerRunner(evidence())

        self.run_step(runner)

        self.assertEqual(runner.commands[-2], ["docker", "rm", "--force", *containers.CONTAINERS])
        self.assertEqual(
            runner.commands[-1],
            ["docker", "volume", "rm", "--force", containers.VOLUME, containers.TLS_VOLUME],
        )

    def test_the_containers_are_removed_when_a_stage_fails(self) -> None:
        runner = DockerRunner(evidence(), failing="start")

        result = self.run_step(runner)

        self.assertFalse(result.ok)
        self.assertEqual(runner.commands[-1][:3], ["docker", "volume", "rm"])
        self.assertEqual(runner.docker("run", "--detach"), [])

    def test_a_connection_outside_the_loopback_in_the_start_is_named_with_call_and_process(
        self,
    ) -> None:
        details = self.fails_with(**{"serve.strace": traced(BIND, EXTERNAL, process="python3")})

        self.assertIn(
            "serve: conexão fora do loopback: connect para 192.0.2.7:443"
            " (processo python3, pid 13)",
            details,
        )

    def test_a_connection_outside_the_loopback_in_the_migration_is_named_with_its_run(self) -> None:
        details = self.fails_with(**{"migrate.strace": traced(EXTERNAL)})

        self.assertIn("migrate: conexão fora do loopback: connect para 192.0.2.7:443", details[0])

    def test_a_dns_query_is_named_with_its_call(self) -> None:
        details = self.fails_with(**{"serve.strace": traced(BIND, QUERY)})

        self.assertIn(
            "serve: consulta de DNS: sendto para 192.0.2.53:53 (processo Core.Host, pid 13)",
            details,
        )

    def test_a_start_that_never_printed_the_ready_line_fails(self) -> None:
        self.assertIn(NOT_READY, self.fails_with(**{"serve.log": VERSIONS}))

    def test_a_host_that_reports_not_ready_fails_even_with_the_line_in_its_output(self) -> None:
        self.assertIn(NOT_READY, self.fails_with(**{"result.txt": codes(ready="no")}))

    def test_a_migration_that_does_not_end_with_zero_fails(self) -> None:
        details = self.fails_with(**{"result.txt": codes(migrate=71)})

        self.assertIn("migrate saiu com código 71, esperado 0", details)

    def test_a_host_that_does_not_stop_with_zero_fails(self) -> None:
        details = self.fails_with(**{"result.txt": codes(serve=137)})

        self.assertIn("serve saiu com código 137, esperado 0", details)

    def test_a_versions_line_without_the_service_fails_naming_it(self) -> None:
        versions = VERSIONS.replace(
            "LanguageServiceVersion=0.1.0", "LanguageServiceVersion=<absent>"
        )

        details = self.fails_with(**{"serve.log": versions + LISTENING})

        self.assertEqual(details[0], "LanguageServiceVersion ausente na linha de versões")

    def test_a_versions_line_without_the_schema_fails_naming_it(self) -> None:
        versions = VERSIONS.replace("SchemaVersion=2", "SchemaVersion=<absent>")

        details = self.fails_with(**{"serve.log": versions + LISTENING})

        self.assertEqual(details[0], "SchemaVersion ausente na linha de versões")

    def test_a_namespace_with_an_interface_besides_the_loopback_fails(self) -> None:
        details = self.fails_with(**{"interfaces.txt": "eth0\nlo\n"})

        self.assertIn("o namespace não ficou só com o loopback", details[0])

    def test_an_empty_trace_fails_because_without_a_trace_nothing_is_proved(self) -> None:
        details = self.fails_with(**{"serve.strace": ""})

        self.assertIn("o rastreador não registrou nada em serve: sem rastro não há prova", details)

    def test_a_host_container_that_wrote_nothing_fails_with_every_reason(self) -> None:
        result = self.run_step(DockerRunner({}))

        self.assertFalse(result.ok)
        self.assertEqual(len(result.details), 10, result.details)

    def test_every_problem_is_reported_not_only_the_first(self) -> None:
        details = self.fails_with(**{"serve.strace": traced(EXTERNAL, QUERY), "serve.log": ""})

        self.assertGreaterEqual(len(details), 5)

    def test_a_host_container_that_cannot_be_created_fails_with_the_output_of_docker(self) -> None:
        runner = DockerRunner(evidence(), failing=f"container:{containers.DATABASE}")

        result = self.run_step(runner)

        self.assertEqual(result.details[0], "o contêiner do núcleo não rodou até o fim")
        self.assertIn("  | ZQX-MARKER-3318 failed", result.details)

    def test_a_host_container_that_cannot_be_started_fails_with_the_output_of_docker(self) -> None:
        start = ["docker", "start", "--attach", containers.HOST]
        runner = DockerRunner({}, breaks=lambda command: list(command) == start)

        result = self.run_step(runner)

        self.assertEqual(result.details[0], "o contêiner do núcleo não rodou até o fim")
        self.assertNotIn("migrate saiu com código nenhum, esperado 0", result.details)

    def test_a_migration_that_runs_past_its_deadline_is_named(self) -> None:
        details = self.fails_with(**{"result.txt": codes(migrate=124)})

        self.assertIn("migrate passou do prazo e foi interrompido", details)

    def test_a_failed_image_build_names_the_image_and_creates_no_container(self) -> None:
        runner = DockerRunner(evidence(), failing="build")

        result = self.run_step(runner)

        self.assertIn("a imagem cdg-offline-build:verify não foi construída", result.details)
        self.assertEqual(runner.docker("create"), [])

    def test_an_image_build_that_stops_advancing_fails_naming_the_stage_it_stopped_at(
        self,
    ) -> None:
        runner = DockerRunner(evidence(), stalled=containers.BUILDER.tag)

        result = self.run_step(runner)

        self.assertFalse(result.ok)
        self.assertIn("a imagem cdg-offline-build:verify não foi construída", result.details)
        self.assertIn(
            "  parou em: #5 [2/2] RUN set -eux; apt-get -o Acquire::Retries=3 update",
            result.details,
        )
        self.assertEqual(runner.docker("create"), [])

    def test_the_three_images_together_have_a_limit_below_the_ceiling_of_the_job(self) -> None:
        runner = DockerRunner(evidence())
        job = fakes.workflow_job(WORKFLOW.read_text(encoding="utf-8"), offline_start.NAME)
        ceiling = int(job.split("timeout-minutes:", 1)[1].split()[0]) * 60

        _ = self.run_step(runner)

        limits = [seconds for verb, seconds in runner.limits if verb == "build"]
        self.assertEqual([containers.IMAGE_SECONDS] * 3, limits)
        self.assertLessEqual(sum(limits), ceiling / 2)

    def test_a_folder_that_cannot_be_assembled_fails_before_the_server_starts(self) -> None:
        runner = DockerRunner(evidence(), failing=containers.BUILD)

        result = self.run_step(runner)

        self.assertIn("a pasta do serviço não foi montada", result.details)
        self.assertEqual(runner.docker("run", "--detach"), [])

    def test_a_server_that_does_not_answer_fails_before_the_host_is_created(self) -> None:
        runner = DockerRunner(evidence(), failing="exec")

        result = self.run_step(runner)

        self.assertIn("o servidor do banco não ficou de pé", result.details)
        self.assertEqual(runner.docker("create", "--name", containers.HOST), [])

    def test_a_failed_publish_fails_under_the_name_of_this_step(self) -> None:
        runner = DockerRunner(evidence(), failing="publish")

        result = self.run_step(runner)

        self.assertEqual((result.ok, result.name), (False, offline_start.NAME))
        self.assertEqual(runner.docker("volume", "create"), [])

    def test_a_missing_project_fails_without_running_anything(self) -> None:
        (self.root / package.PROJECT).unlink()
        runner = DockerRunner(evidence())

        result = self.run_step(runner)

        self.assertFalse(result.ok)
        self.assertEqual(runner.commands, [])


class OfflineStartWorkflowTests(unittest.TestCase):
    def setUp(self) -> None:
        text = WORKFLOW.read_text(encoding="utf-8")
        self.job = fakes.workflow_job(text, offline_start.NAME)

    def test_the_job_runs_the_step_on_linux(self) -> None:
        self.assertIn("runs-on: ubuntu-26.04", self.job)
        self.assertIn("run: python tools/ci/offline_start.py\n", self.job)

    def test_the_job_runs_only_on_the_schedule_and_the_manual_run(self) -> None:
        self.assertIn(
            "if: ${{ !cancelled() && needs.changes.outputs.heavy != 'false' && "
            "(github.event_name == 'schedule' || github.event_name == 'workflow_dispatch') }}",
            self.job,
        )

    def test_the_job_has_the_sdk_the_publish_needs(self) -> None:
        self.assertIn("actions/setup-dotnet@", self.job)


if __name__ == "__main__":
    unittest.main()
