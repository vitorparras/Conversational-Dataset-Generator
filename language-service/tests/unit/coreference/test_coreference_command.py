"""The measuring command: its options, its report and its exit code."""

import json
import platform
import re
import sys
from pathlib import Path
from types import SimpleNamespace

import measure_coreference
import pytest
from coreference.corpus import Span
from coreference.measurement import Probe, Resolver
from coreference.sizing import Memory, process_memory

from support.coreference_chains import steady_probe

USAGE_ERROR = 2


def _one_mixed_message(tmp_path: Path, text: str) -> Path:
    corpus = tmp_path / "corpus.json"
    message = f'{{"author": "p1", "name": "NOME_A", "text": "{text}", "mixed": true}}'
    corpus.write_text(f'{{"conversations": [{{"messages": [{message}]}}]}}', encoding="utf-8")
    return corpus


def _spans_of(text: str, word: str) -> tuple[Span, ...]:
    return tuple(Span(*found.span()) for found in re.finditer(word, text))


def _fuse_both(text: str) -> tuple[tuple[Span, ...], ...]:
    return ((*_spans_of(text, "NOME_C"), *_spans_of(text, "NOME_D")),)


def _link_each_name(text: str) -> tuple[tuple[Span, ...], ...]:
    return (_spans_of(text, "NOME_C"),)


def _fused_model(_model: str) -> Resolver:
    return _fuse_both


def _linking_model(_model: str) -> Resolver:
    return _link_each_name


def test_model_below_the_threshold_fails_the_measurement(
    monkeypatch: pytest.MonkeyPatch, capsys: pytest.CaptureFixture[str], tmp_path: Path
) -> None:
    corpus = _one_mixed_message(tmp_path, "o [NOME_C|p3] and o [NOME_D|p4]")
    monkeypatch.setattr(measure_coreference, "RESOLVERS", {"fused": _fused_model})
    monkeypatch.setattr(measure_coreference, "PROBE", steady_probe())

    exit_code = measure_coreference.main(["fused", "m", "--corpus", str(corpus), "--sizes", "1"])

    assert exit_code == 1
    assert capsys.readouterr().err.splitlines()[-2:] == [
        "measure_coreference.py: reprovado: precisão: 0,000 abaixo de 0,950",
        "measure_coreference.py: reprovado: precisão nas mensagens que misturam línguas: "
        "0,000 abaixo de 0,950",
    ]


def test_model_with_precision_one_passes_the_measurement(
    monkeypatch: pytest.MonkeyPatch, capsys: pytest.CaptureFixture[str], tmp_path: Path
) -> None:
    corpus = _one_mixed_message(tmp_path, "o [NOME_C|p3] and o [NOME_C|p3]")
    monkeypatch.setattr(measure_coreference, "RESOLVERS", {"linked": _linking_model})
    monkeypatch.setattr(measure_coreference, "PROBE", steady_probe())

    exit_code = measure_coreference.main(["linked", "m", "--corpus", str(corpus), "--sizes", "1"])

    captured = capsys.readouterr()
    assert exit_code == 0
    assert json.loads(captured.out)["scores"]["precision"] == {
        "hits": 1,
        "total": 1,
        "value": 1.0,
    }
    assert "reprovado" not in captured.err


def test_the_report_names_the_model_file_without_its_folder(
    monkeypatch: pytest.MonkeyPatch, capsys: pytest.CaptureFixture[str], tmp_path: Path
) -> None:
    corpus = _one_mixed_message(tmp_path, "o [NOME_C|p3] and o [NOME_C|p3]")
    monkeypatch.setattr(measure_coreference, "RESOLVERS", {"linked": _linking_model})
    monkeypatch.setattr(measure_coreference, "PROBE", steady_probe())

    measure_coreference.main(["linked", "/home/PESSOA_1/modelos/coref.pt", "--corpus", str(corpus)])

    captured = capsys.readouterr()
    assert json.loads(captured.out)["model"] == "coref.pt"
    assert "PESSOA_1" not in captured.out + captured.err


def test_the_report_carries_the_value_of_each_ratio(
    monkeypatch: pytest.MonkeyPatch, capsys: pytest.CaptureFixture[str], tmp_path: Path
) -> None:
    corpus = _one_mixed_message(tmp_path, "o [NOME_C|p3], o [NOME_C|p3] and o [NOME_D|p4]")
    monkeypatch.setattr(measure_coreference, "RESOLVERS", {"fused": _fused_model})
    monkeypatch.setattr(measure_coreference, "PROBE", steady_probe())

    measure_coreference.main(["fused", "m", "--corpus", str(corpus), "--sizes", "1"])

    scores = json.loads(capsys.readouterr().out)["scores"]
    # three linked pairs, one of them right; both people share the group; no mention of the author
    third = {"hits": 1, "total": 3, "value": 1 / 3}
    whole = {"hits": 1, "total": 1, "value": 1.0}
    fused = {"hits": 2, "total": 2, "value": 1.0}
    nothing = {"hits": 0, "total": 0, "value": 0.0}
    assert scores == {
        "precision": third,
        "recall": whole,
        "fusion": fused,
        "mixed_precision": third,
        "mixed_fusion": fused,
        "author_precision": nothing,
        "author_recall": nothing,
    }


@pytest.mark.parametrize(
    ("option", "values", "message"),
    [
        ("--sizes", ["0"], "--sizes: cada tamanho precisa ser positivo"),
        ("--sizes", ["10", "-1"], "--sizes: cada tamanho precisa ser positivo"),
        ("--min-precision", ["-0.01"], "--min-precision: o limiar precisa estar entre 0 e 1"),
        ("--min-precision", ["1.01"], "--min-precision: o limiar precisa estar entre 0 e 1"),
        ("--min-precision", ["nan"], "--min-precision: o limiar precisa estar entre 0 e 1"),
    ],
)
def test_an_option_out_of_range_is_refused(
    capsys: pytest.CaptureFixture[str], option: str, values: list[str], message: str
) -> None:
    with pytest.raises(SystemExit) as refusal:
        measure_coreference.main(["stanza", "m", option, *values])

    assert refusal.value.code == USAGE_ERROR
    assert capsys.readouterr().err.endswith(f"error: {message}\n")


@pytest.mark.parametrize("threshold", ["0", "1"])
def test_the_ends_of_the_threshold_range_are_accepted(
    monkeypatch: pytest.MonkeyPatch, tmp_path: Path, threshold: str
) -> None:
    corpus = _one_mixed_message(tmp_path, "o [NOME_C|p3] and o [NOME_C|p3]")
    monkeypatch.setattr(measure_coreference, "RESOLVERS", {"linked": _linking_model})
    monkeypatch.setattr(measure_coreference, "PROBE", steady_probe())
    options = ["--corpus", str(corpus), "--sizes", "1", "--min-precision", threshold]

    assert measure_coreference.main(["linked", "m", *options]) == 0


def _linux_status(_path: Path, **_options: str) -> str:
    return "VmRSS:\t5 kB\nVmHWM:\t7 kB\n"


def test_the_peak_memory_on_windows_is_the_peak_working_set(
    monkeypatch: pytest.MonkeyPatch,
) -> None:
    process = SimpleNamespace(memory_info=lambda: SimpleNamespace(rss=5, peak_wset=7))
    monkeypatch.setitem(sys.modules, "psutil", SimpleNamespace(Process=lambda: process))
    monkeypatch.setattr(platform, "system", lambda: "Windows")

    assert process_memory() == Memory(rss=5, peak=7)


def test_the_peak_memory_on_linux_is_the_high_water_mark(monkeypatch: pytest.MonkeyPatch) -> None:
    process = SimpleNamespace(memory_info=lambda: SimpleNamespace(rss=5))
    monkeypatch.setitem(sys.modules, "psutil", SimpleNamespace(Process=lambda: process))
    monkeypatch.setattr(platform, "system", lambda: "Linux")
    monkeypatch.setattr(Path, "read_text", _linux_status)

    assert process_memory() == Memory(rss=5, peak=7 * 1024)


def test_a_system_other_than_windows_and_linux_has_no_peak_memory(
    monkeypatch: pytest.MonkeyPatch,
) -> None:
    process = SimpleNamespace(memory_info=lambda: SimpleNamespace(rss=5))
    monkeypatch.setitem(sys.modules, "psutil", SimpleNamespace(Process=lambda: process))
    monkeypatch.setattr(platform, "system", lambda: "Darwin")

    assert process_memory() == Memory(rss=5, peak=None)


def test_the_table_gives_the_peak_memory_in_mib(
    monkeypatch: pytest.MonkeyPatch, capsys: pytest.CaptureFixture[str], tmp_path: Path
) -> None:
    corpus = _one_mixed_message(tmp_path, "o [NOME_C|p3] and o [NOME_C|p3]")
    probe = Probe(clock=lambda: 0.0, memory=lambda: Memory(rss=0, peak=3 * 1024 * 1024))
    monkeypatch.setattr(measure_coreference, "RESOLVERS", {"linked": _linking_model})
    monkeypatch.setattr(measure_coreference, "PROBE", probe)

    measure_coreference.main(["linked", "m", "--corpus", str(corpus), "--sizes", "1"])

    assert capsys.readouterr().err.splitlines()[-1].endswith("pico      3.0 MiB")


def test_the_table_says_the_peak_memory_was_not_measured(
    monkeypatch: pytest.MonkeyPatch, capsys: pytest.CaptureFixture[str], tmp_path: Path
) -> None:
    corpus = _one_mixed_message(tmp_path, "o [NOME_C|p3] and o [NOME_C|p3]")
    probe = Probe(clock=lambda: 0.0, memory=lambda: Memory(rss=0, peak=None))
    monkeypatch.setattr(measure_coreference, "RESOLVERS", {"linked": _linking_model})
    monkeypatch.setattr(measure_coreference, "PROBE", probe)

    measure_coreference.main(["linked", "m", "--corpus", str(corpus), "--sizes", "1"])

    captured = capsys.readouterr()
    assert json.loads(captured.out)["sizes"][0]["memory"] == {"rss": 0, "peak": None}
    assert captured.err.splitlines()[-1].endswith("pico sem medida")
