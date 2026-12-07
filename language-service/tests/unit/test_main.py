"""The entry point refuses bad arguments and a missing secret, and a missing model by its code."""

import io
import sys

import pytest

from language_service import app
from language_service.__main__ import main
from language_service.startup import (
    EXIT_MODEL,
    EXIT_USAGE,
    MISSING_SECRET_MESSAGE,
    MODEL_MISSING_MESSAGE,
    USAGE,
)
from support.synthetic import SECRET

# Written out, not read from the service: the core's startup check names it; 2 and 3 are taken.
CODE_THE_CORE_REPORTS = 4


def test_main_without_port_exits_with_usage(capsys: pytest.CaptureFixture[str]) -> None:
    code = main([])

    assert (code, capsys.readouterr().err) == (EXIT_USAGE, USAGE + "\n")


def test_main_without_secret_exits_with_usage(
    monkeypatch: pytest.MonkeyPatch, capsys: pytest.CaptureFixture[str]
) -> None:
    monkeypatch.setattr(sys, "stdin", io.TextIOWrapper(io.BytesIO(b"")))

    code = main(["--port", "8123"])

    assert (code, capsys.readouterr().err) == (EXIT_USAGE, MISSING_SECRET_MESSAGE + "\n")


def test_main_without_the_model_exits_before_announcing_the_port(
    monkeypatch: pytest.MonkeyPatch, capsys: pytest.CaptureFixture[str]
) -> None:
    monkeypatch.setattr(sys, "stdin", io.TextIOWrapper(io.BytesIO(SECRET + b"\n")))
    monkeypatch.setattr(app, "MODEL", "zqx_marker_no_such_model")

    code = main(["--port", "0"])

    captured = capsys.readouterr()
    assert (code, captured.err, captured.out) == (EXIT_MODEL, MODEL_MISSING_MESSAGE + "\n", "")
    assert code == CODE_THE_CORE_REPORTS
