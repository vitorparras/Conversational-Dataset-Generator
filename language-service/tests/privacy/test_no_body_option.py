"""No option of the service brings the body of a request to the log (issue #107, CA-5).

The only setting the process takes is ``--port N``; the server keeps its access log off and no log
configuration of its own; the root log stays at INFO; and nothing is read from the environment.
"""

import io
import logging
import re
from collections.abc import Iterator
from pathlib import Path
from typing import Final

import pytest

from language_service.app import create_app
from language_service.logging_ import install_root_handler
from language_service.server import build_config
from language_service.startup import PORT_OPTION, parse_port
from support.recognizers import NOTHING
from support.synthetic import SECRET

SOURCE: Final = Path(__file__).resolve().parents[2] / "src" / "language_service"
SETTING_READERS: Final = re.compile(
    r"\b(?:os\.environ|environ|getenv|argparse|getopt|optparse|click|typer|dotenv|sys\.argv"
    r"|logging\.config|dictConfig|fileConfig|configparser|tomllib)\b"
)
OTHER_OPTIONS: Final = (
    [PORT_OPTION, "0", "--log-level", "debug"],
    [PORT_OPTION, "0", "--access-log"],
    [PORT_OPTION, "0", "--log-body"],
    ["--log-config", "log.json"],
    ["--verbose"],
)


@pytest.fixture
def restored_root() -> Iterator[None]:
    """The root log is put back as it was after the test."""
    root = logging.getLogger()
    saved, level = list(root.handlers), root.level
    yield
    root.handlers[:] = saved
    root.setLevel(level)
    logging.captureWarnings(False)


def setting_readers() -> list[tuple[str, str]]:
    """Each file of the service and the reader of a setting it names: options or environment."""
    return [
        (path.name, found)
        for path in sorted(SOURCE.rglob("*.py"))
        for found in SETTING_READERS.findall(path.read_text(encoding="utf-8"))
    ]


@pytest.mark.usefixtures("restored_root")
def test_no_option_prints_the_request_body() -> None:
    config = build_config(create_app(SECRET, NOTHING), 0)
    install_root_handler(io.StringIO())

    assert (
        (config.access_log, config.log_config, config.log_level),
        logging.getLogger().level,
        [parse_port(argv) for argv in OTHER_OPTIONS],
        setting_readers(),
    ) == (
        (False, None, None),
        logging.INFO,
        [None] * len(OTHER_OPTIONS),
        [("__main__.py", "sys.argv")],
    )
