using Core.Boundary.Text;
using Core.Persistence.Content.Arbitrating;

namespace Core.Host.Marking;

/// <summary>
/// The words a span kept in code points points to, in the text that was opened. A span whose text changed after it was marked, or that no longer fits in it, points to none: it is never shown over other words.
/// </summary>
internal static class SupportWords
{
    /// <summary>Where each code point of the text begins, and where the text ends.</summary>
    internal static IReadOnlyList<int> PlacesOf(string text)
    {
        List<int> places = [0];
        foreach (var point in new TextBoundaries().CodePoints(text))
        {
            places.Add(places[^1] + point.Length);
        }

        return places;
    }

    /// <summary>The words of the span; none when it no longer points to what was marked.</summary>
    internal static string? Of(string text, BlindSupport span)
    {
        var places = PlacesOf(text);
        return Resolves(span, places) ? text[places[span.Start]..places[span.End]] : null;
    }

    /// <summary>The whole text, cut where what any of the spans covers begins and ends.</summary>
    internal static IReadOnlyList<(string Text, bool Marked)> Pieces(string text, IEnumerable<BlindSupport> spans)
    {
        var places = PlacesOf(text);
        List<(string, bool)> pieces = [];
        var at = 0;
        foreach (var span in spans.Where(span => Resolves(span, places)).OrderBy(span => span.Start))
        {
            var (start, end) = (Math.Max(at, places[span.Start]), places[span.End]);
            if (start >= end)
            {
                continue;
            }

            if (start > at)
            {
                pieces.Add((text[at..start], false));
            }

            pieces.Add((text[start..end], true));
            at = end;
        }

        if (at < text.Length)
        {
            pieces.Add((text[at..], false));
        }

        return pieces;
    }

    private static bool Resolves(BlindSupport span, IReadOnlyList<int> places) => !span.Stale && span.Start >= 0 && span.Start < span.End && span.End < places.Count;
}
