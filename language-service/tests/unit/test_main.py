"""The entry point refuses bad arguments and a missing secret, and a missing model by its code."""

import io
import sys

import pytest

from language_service import app
from language_service.__main__ import main
from language_service.startup import (
    EXIT_MODEL,
    EXIT_USAGE,
    STARTUP_LINE_MISSING_MESSAGE,
    USAGE,
)
from support.synthetic import SECRET

# Written out, not read from the service: the core's startup check names it; 2 and 3 are taken.
CODE_THE_CORE_REPORTS = 4
# Written out too: the operator reads this line in the core's log.
MODEL_MISSING_LINE = "o modelo de português não pôde ser carregado; o serviço não sobe sem ele\n"


def test_main_without_port_exits_with_usage(capsys: pytest.CaptureFixture[str]) -> None:
    code = main([])

    assert (code, capsys.readouterr().err) == (EXIT_USAGE, USAGE + "\n")


def test_main_without_secret_exits_with_usage(
    monkeypatch: pytest.MonkeyPatch, capsys: pytest.CaptureFixture[str]
) -> None:
    monkeypatch.setattr(sys, "stdin", io.TextIOWrapper(io.BytesIO(b"")))

    code = main(["--port", "8123"])

    assert (code, capsys.readouterr().err) == (EXIT_USAGE, STARTUP_LINE_MISSING_MESSAGE + "\n")


def test_main_without_the_model_exits_before_announcing_the_port(
    monkeypatch: pytest.MonkeyPatch, capsys: pytest.CaptureFixture[str]
) -> None:
    monkeypatch.setattr(sys, "stdin", io.TextIOWrapper(io.BytesIO(SECRET + b"\n")))
    monkeypatch.setattr(app, "MODEL", "zqx_marker_no_such_model")

    code = main(["--port", "0"])

    captured = capsys.readouterr()
    assert (code, captured.err, captured.out) == (EXIT_MODEL, MODEL_MISSING_LINE, "")
    assert code == CODE_THE_CORE_REPORTS


@pytest.mark.parametrize(
    "failure",
    [ImportError("zqx-marker"), ValueError("zqx-marker")],
    ids=["broken-on-import", "built-for-another-spacy"],
)
def test_main_with_a_model_that_cannot_load_exits_like_a_missing_one(
    failure: Exception, monkeypatch: pytest.MonkeyPatch, capsys: pytest.CaptureFixture[str]
) -> None:
    def refuse(*_: object, **__: object) -> None:
        raise failure

    monkeypatch.setattr(sys, "stdin", io.TextIOWrapper(io.BytesIO(SECRET + b"\n")))
    monkeypatch.setattr(app.spacy, "load", refuse)

    code = main(["--port", "0"])

    captured = capsys.readouterr()
    assert (code, captured.err, captured.out) == (CODE_THE_CORE_REPORTS, MODEL_MISSING_LINE, "")
