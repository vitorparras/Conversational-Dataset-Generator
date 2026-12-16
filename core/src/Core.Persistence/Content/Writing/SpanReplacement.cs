namespace Core.Persistence.Content.Writing;

/// <summary>A span of a pseudonymized text a marker takes the place of.</summary>
/// <param name="Start">The first code point of the span.</param>
/// <param name="End">The code point after the last one.</param>
/// <param name="DrawMarker">Draws a marker of the kind that takes its place.</param>
internal sealed record SpanReplacement(int Start, int End, Func<string> DrawMarker);
