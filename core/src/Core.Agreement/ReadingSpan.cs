namespace Core.Agreement;

/// <summary>The stretch of the text a person marked, in code points.</summary>
/// <param name="Start">The first one marked.</param>
/// <param name="End">The one after the last marked.</param>
/// <param name="Stale">Whether the text changed after it was marked.</param>
public sealed record ReadingSpan(int Start, int End, bool Stale);
