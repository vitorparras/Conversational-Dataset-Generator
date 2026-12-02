using Core.Ingestion.Deciding;

namespace Core.Ingestion.Sanitizing;

/// <summary>
/// The edits of a step as the sanitizer applies them (contracts of phase 004): a removal that touches an occurrence, whatever its destination, reaches over the whole of it, and
/// edits that then overlap become one removal, under the marker of the first, so that an occurrence a step removes leaves whole.
/// </summary>
internal static class WholeRemovals
{
    /// <summary>The edits given, ordered and disjoint, with each removal widened over every occurrence it touches.</summary>
    /// <param name="edits">The edits of the step, ordered and disjoint.</param>
    /// <param name="occurrences">The occurrences, in the positions of the text the step received.</param>
    internal static IReadOnlyList<SanitizationEdit> Widened(IEnumerable<SanitizationEdit> edits, IEnumerable<DecidedOccurrence> occurrences)
    {
        var spans = occurrences
            .Where(decided => decided.Occurrence.Start < decided.Occurrence.End)
            .Select(decided => (decided.Occurrence.Start, decided.Occurrence.End))
            .ToList();
        var widened = edits.ToList();
        var changed = spans.Count > 0;
        while (changed)
        {
            var next = Joined(widened.ConvertAll(edit => Reached(edit, spans)));
            changed = !next.SequenceEqual(widened);
            widened = next;
        }

        return widened;
    }

    /// <summary>The edit, when it is a removal, from the first start to the last end of the occurrences it touches; any other edit as it came.</summary>
    private static SanitizationEdit Reached(SanitizationEdit edit, List<(int Start, int End)> spans)
    {
        if (edit.Marker is null)
        {
            return edit;
        }

        var (start, end) = (edit.Start, edit.End);
        foreach (var (spanStart, spanEnd) in spans.Where(span => span.Start < edit.End && edit.Start < span.End))
        {
            (start, end) = (Math.Min(start, spanStart), Math.Max(end, spanEnd));
        }

        return start == edit.Start && end == edit.End ? edit : edit with { Start = start, End = end };
    }

    /// <summary>The edits in order, each run of edits that overlap one another made one removal under the first marker of the run.</summary>
    private static List<SanitizationEdit> Joined(IEnumerable<SanitizationEdit> edits)
    {
        var joined = new List<SanitizationEdit>();
        foreach (var edit in edits.OrderBy(edit => edit.Start))
        {
            if (joined.Count > 0 && edit.Start < joined[^1].End)
            {
                var last = joined[^1];
                joined[^1] = new SanitizationEdit(last.Start, Math.Max(last.End, edit.End), last.Marker ?? edit.Marker);
                continue;
            }

            joined.Add(edit);
        }

        return joined;
    }
}
