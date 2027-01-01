namespace Core.Persistence.Content;

/// <summary>The reading of an item by its spans, whole: what it found, which may be nothing, or why it did not decide.</summary>
/// <param name="Header">Who read which item, in which campaign and version, with the reason of who did not decide; with no span and no label of its own.</param>
/// <param name="Clearance">The clearance of the text read, which the limits of every span were measured under.</param>
/// <param name="Spans">The spans, each with its label; none when nothing is marked in the item, or when the reading did not decide.</param>
public sealed record SpanReading(AnnotationRow Header, long Clearance, IReadOnlyList<AnnotationRow> Spans);
