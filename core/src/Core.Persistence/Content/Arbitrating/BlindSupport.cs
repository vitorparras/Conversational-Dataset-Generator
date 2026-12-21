namespace Core.Persistence.Content.Arbitrating;

/// <summary>A span that supports a reading, in code points of the text of the item.</summary>
/// <param name="Start">The code points before the span.</param>
/// <param name="End">The code points up to the end of the span.</param>
/// <param name="Stale">Whether the text changed after the span was marked, so that the limits point to other words.</param>
public sealed record BlindSupport(int Start, int End, bool Stale);
