"""Conversations of a chosen size and the memory of the measuring process."""

from __future__ import annotations

import importlib
import itertools
import platform
from collections.abc import Sequence
from dataclasses import dataclass
from pathlib import Path

from coreference.corpus import Message


@dataclass(frozen=True)
class Memory:
    """Resident and peak memory of the process, in bytes; no peak where the system gives none."""

    rss: int
    peak: int | None


@dataclass(frozen=True)
class SizeRow:
    """One conversation size: its messages and characters, the analysis time and the memory."""

    messages: int
    chars: int
    seconds: float
    memory: Memory


def cycled(conversations: Sequence[Sequence[Message]], count: int) -> tuple[Message, ...]:
    """`count` messages taken in order from the corpus, starting over when it ends."""
    pool = [message for messages in conversations for message in messages]
    return tuple(itertools.islice(itertools.cycle(pool), count))


def process_memory() -> Memory:
    """RSS by psutil; the peak is peak_wset on Windows, VmHWM on Linux and none elsewhere."""
    info = importlib.import_module("psutil").Process().memory_info()
    peak = _linux_peak() if platform.system() == "Linux" else getattr(info, "peak_wset", None)
    return Memory(rss=int(info.rss), peak=peak)


def _linux_peak() -> int:
    for line in Path("/proc/self/status").read_text(encoding="ascii").splitlines():
        if line.startswith("VmHWM:"):
            return int(line.split()[1]) * 1024
    raise ValueError("VmHWM missing from /proc/self/status")
