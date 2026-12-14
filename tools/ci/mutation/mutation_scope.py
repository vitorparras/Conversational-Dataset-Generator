"""What a mutation run reads once: the whole of each critical module (decisão 0082)."""

from __future__ import annotations

from dataclasses import dataclass

from ci.shared.areas_doc import Area

from .mutation_policy import MutationPolicy


@dataclass(frozen=True)
class Round:
    """What one run reads once: every area and the rules of the mutation."""

    areas: tuple[Area, ...]
    policy: MutationPolicy
