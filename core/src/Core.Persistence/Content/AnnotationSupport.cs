using System.Globalization;

namespace Core.Persistence.Content;

/// <summary>A span that supported an annotation, as the server cut it from the text it showed, with the clearance of that text, which a change of it takes away.</summary>
/// <param name="ItemId">The item the span is of.</param>
/// <param name="Unit">The number of the span in the item: zero for the whole text, then each sentence from one on.</param>
/// <param name="Start">The code points before the span.</param>
/// <param name="End">The code points up to the end of the span.</param>
/// <param name="Clearance">The clearance of the item when the text was shown.</param>
public sealed record AnnotationSupport(long ItemId, int Unit, int Start, int End, long Clearance)
{
    /// <summary>The spans as they are kept, one per line; none when there is none, which is the whole as the support.</summary>
    /// <param name="spans">The spans, in the order they are kept.</param>
    public static string? LinesOf(IEnumerable<AnnotationSupport> spans)
    {
        ArgumentNullException.ThrowIfNull(spans);
        var lines = string.Join('\n', spans.Select(span => string.Create(CultureInfo.InvariantCulture, $"{span.ItemId}:{span.Unit}:{span.Start}:{span.End}:{span.Clearance}")));
        return lines.Length == 0 ? null : lines;
    }

    /// <summary>The spans the lines keep, in their order.</summary>
    /// <param name="lines">The spans as they are kept; none when there is none.</param>
    public static IReadOnlyList<AnnotationSupport> Of(string? lines) => [.. (lines ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(One)];

    private static AnnotationSupport One(string line)
    {
        var parts = line.Split(':');
        return new AnnotationSupport(
            long.Parse(parts[0], CultureInfo.InvariantCulture), int.Parse(parts[1], CultureInfo.InvariantCulture), int.Parse(parts[2], CultureInfo.InvariantCulture),
            int.Parse(parts[3], CultureInfo.InvariantCulture), long.Parse(parts[4], CultureInfo.InvariantCulture));
    }
}
