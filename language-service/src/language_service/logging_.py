"""The log of the service: fixed fields only, so no text or offset has a way in.

Importing this module installs nothing; ``install_root_handler`` is called by the entry point.
"""

import json
import logging
import sys
import time
from collections import Counter
from collections.abc import Generator, Mapping
from contextlib import contextmanager
from dataclasses import dataclass
from enum import StrEnum
from typing import Final, TextIO, override

from language_service.contract import AnalyzeItemResponse, AnalyzeResponse

FIELDS_ATTRIBUTE: Final = "fields"
OWN_LOGGER: Final = "language_service"
ANALYZED: Final = "analyzed"
ANALYSIS_FAILED: Final = "analysis_failed"
NANOSECONDS_PER_MILLISECOND: Final = 1_000_000


class UnknownLogFieldError(ValueError):
    """A programming error: a log call carried a key that is not a ``LogField``."""


class LogField(StrEnum):
    """A key allowed on a log line: pointers and counts, never content."""

    REFERENCE = "reference"
    CHARS = "chars"
    ELAPSED_MS = "elapsed_ms"
    MODEL_VERSION = "model_version"
    COUNT_BY_KIND = "count_by_kind"
    STEP = "step"
    OUTCOME = "outcome"


ALLOWED: Final = frozenset(field.value for field in LogField)


class Outcome(StrEnum):
    """The two ways an analysis ends."""

    OK = "ok"
    FAILED = "failed"


class Step(StrEnum):
    """The stages of an analysis, named so that a failure points at one without quoting input."""

    RECOGNIZE = "recognize"
    RESPOND = "respond"


@dataclass(frozen=True)
class AnalysisSummary:
    """The reference of the request, the size of its text and what the analysis found, by count."""

    reference: str
    chars: int
    elapsed_ms: int
    model_version: str | None
    count_by_kind: Mapping[str, int]


class AnalysisWatch:
    """Moves forward only through ``reach`` and ``answer``; the log reads where it stopped."""

    def __init__(self) -> None:
        self._step = Step.RECOGNIZE
        self._response: AnalyzeResponse | AnalyzeItemResponse | None = None

    @property
    def step(self) -> Step:
        return self._step

    @property
    def response(self) -> AnalyzeResponse | AnalyzeItemResponse | None:
        return self._response

    def reach(self, step: Step) -> None:
        self._step = step

    def answer[R: (AnalyzeResponse, AnalyzeItemResponse)](self, response: R) -> R:
        """Records ``response`` as the answer of the request and hands it back."""
        self._response = response
        return response


class FixedFieldFormatter(logging.Formatter):
    """Renders the service's own message template as the event, never arguments or a traceback.

    A record from any other logger is named by its logger only: its message may hold input text.

    A key outside ``LogField`` raises, so a new field is a decision and not a slip.
    """

    @override
    def format(self, record: logging.LogRecord) -> str:
        fields: dict[str, object] = getattr(record, FIELDS_ATTRIBUTE, {})
        unknown = sorted(set(fields) - ALLOWED)
        if unknown:
            raise UnknownLogFieldError(f"log fields outside the allowed list: {unknown}")
        line = {"level": record.levelname, "event": _event_of(record), **fields}
        return json.dumps(line, ensure_ascii=True)


def _event_of(record: logging.LogRecord) -> str:
    if record.name == OWN_LOGGER or record.name.startswith(f"{OWN_LOGGER}."):
        return str(record.msg)
    return record.name


class FixedFieldHandler(logging.StreamHandler[TextIO]):
    """Writes to ``stream``; the standard handler would swallow a wrong key, this one raises."""

    def __init__(self, stream: TextIO) -> None:
        super().__init__(stream)
        self.setFormatter(FixedFieldFormatter())

    @override
    def handleError(self, record: logging.LogRecord) -> None:
        error = sys.exc_info()[1]
        if isinstance(error, UnknownLogFieldError):
            raise error
        super().handleError(record)


def install_root_handler(stream: TextIO) -> None:
    """Makes ``stream`` the only destination of the process's log and of its warnings."""
    # A library may hang its own handler on import, as spaCy does; its records still reach the root.
    for logger in logging.Logger.manager.loggerDict.values():
        if isinstance(logger, logging.Logger):
            logger.handlers.clear()
    root = logging.getLogger()
    root.handlers[:] = [FixedFieldHandler(stream)]
    root.setLevel(logging.INFO)
    logging.captureWarnings(True)


@dataclass(frozen=True)
class RequestLog:
    """Writes the success line or the failure line of a request, each with its fixed fields."""

    logger: logging.Logger

    @contextmanager
    def watch(self, reference: str, chars: int) -> Generator[AnalysisWatch]:
        """Times the request; on leaving, writes the success line if answered, else the failure."""
        watch = AnalysisWatch()
        started = time.monotonic_ns()
        try:
            yield watch
        finally:
            elapsed_ms = (time.monotonic_ns() - started) // NANOSECONDS_PER_MILLISECOND
            self._close(watch, reference, chars, elapsed_ms)

    def _close(self, watch: AnalysisWatch, reference: str, chars: int, elapsed_ms: int) -> None:
        if watch.response is None:
            self._failed(reference, watch.step)
            return
        kinds = Counter(occurrence.kind for occurrence in watch.response.occurrences)
        self._analyzed(
            AnalysisSummary(reference, chars, elapsed_ms, watch.response.model_version, kinds)
        )

    def _analyzed(self, summary: AnalysisSummary) -> None:
        fields = {
            LogField.REFERENCE: summary.reference,
            LogField.CHARS: summary.chars,
            LogField.ELAPSED_MS: summary.elapsed_ms,
            LogField.MODEL_VERSION: summary.model_version,
            LogField.COUNT_BY_KIND: dict(summary.count_by_kind),
            LogField.OUTCOME: Outcome.OK,
        }
        self.logger.info(ANALYZED, extra={FIELDS_ATTRIBUTE: fields})

    def _failed(self, reference: str, step: Step) -> None:
        fields = {
            LogField.REFERENCE: reference,
            LogField.STEP: step,
            LogField.OUTCOME: Outcome.FAILED,
        }
        self.logger.error(ANALYSIS_FAILED, extra={FIELDS_ATTRIBUTE: fields})
