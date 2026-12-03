"""A resolver answering with chains chosen by the test over the gold mentions, and a fixed probe."""

from collections.abc import Callable, Sequence

from coreference.corpus import Conversation, Span
from coreference.measurement import Probe
from coreference.sizing import Memory

FIRST, SECOND, THIRD, FOURTH = "g1", "g2", "g3", "g4"


def steady_probe() -> Probe:
    """A clock that stands still and no memory in use."""
    return Probe(clock=lambda: 0.0, memory=lambda: Memory(rss=0, peak=0))


def chains_by_label(
    conversation: Conversation, labels: Sequence[str | None]
) -> Callable[[str], tuple[tuple[Span, ...], ...]]:
    """One chain per label, holding the mentions given that label; `None` leaves a mention out."""
    grouped: dict[str | None, list[Span]] = {None: []}
    for mention, label in zip(conversation.mentions, labels, strict=True):
        grouped.setdefault(label, []).append(mention.span)
    del grouped[None]
    chains = tuple(tuple(spans) for spans in grouped.values())
    return lambda _text: chains
