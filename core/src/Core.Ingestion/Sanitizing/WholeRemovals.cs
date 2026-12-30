using Core.Ingestion.Deciding;

namespace Core.Ingestion.Sanitizing;

/// <summary>
/// The edits of a step as the sanitizer applies them (contracts of phase 004): a removal that touches an occurrence, whatever its destination, reaches over the whole of it and of each
/// electronic address the occurrence touches, and edits that then overlap become one removal, under the marker of the first, so that an occurrence a step removes leaves whole. A removal in an
/// address leaves the rest only when the rest is still the address: the removal takes no at sign, and no at sign, no letter and no digit of the address comes after it. The address the step finds by its form leaves as the step found it.
/// </summary>
internal static class WholeRemovals
{
    /// <summary>The edits given, ordered and disjoint, with each removal widened over every occurrence and every address it does not leave whole.</summary>
    /// <param name="edits">The edits of the step, ordered and disjoint.</param>
    /// <param name="occurrences">The occurrences, in the positions of the text the step received.</param>
    /// <param name="points">Gives the code points of the text the step received; asked only when the step removes something.</param>
    internal static IReadOnlyList<SanitizationEdit> Widened(IReadOnlyList<SanitizationEdit> edits, IEnumerable<DecidedOccurrence> occurrences, Func<string[]> points)
    {
        var removals = edits.Where(edit => edit.Marker is not null).ToList();
        if (removals.Count == 0)
        {
            return edits;
        }

        var text = points();
        var addresses = AddressStretches.Find(WithoutFound(text, removals)).ToList();
        var left = Left(text, removals);
        var spans = occurrences
            .Select(decided => decided.Occurrence)
            .Where(occurrence => occurrence.Start < occurrence.End)
            .Select(occurrence => new Marked(occurrence.Start, occurrence.End, AddressStretches.Whole(addresses, occurrence.Start, occurrence.End)))
            .Concat(addresses.Where(address => Parted(text, left, removals, address)).Select(address => new Marked(address.Start, address.End, address)))
            .ToList();
        var widened = edits.ToList();
        var changed = true;
        while (changed)
        {
            var next = Joined(widened.ConvertAll(edit => Reached(edit, spans)));
            changed = !next.SequenceEqual(widened);
            widened = next;
        }

        return widened;
    }

    /// <summary>The text with a space in place of each address the step finds by its form and removes, so that what is glued to it is not read as a part of it.</summary>
    private static string[] WithoutFound(string[] text, List<SanitizationEdit> removals)
    {
        string[] left = [.. text];
        foreach (var found in IdentifierWords.Find(text).Where(found => found.Marker == SanitizationMarker.Contact && removals.Exists(edit => edit.Start <= found.Start && found.End <= edit.End)))
        {
            Array.Fill(left, " ", found.Start, found.End - found.Start);
        }

        return left;
    }

    /// <summary>The visible text the removals leave, without the markers it already had, each code point at its position.</summary>
    private static string[] Left(string[] text, List<SanitizationEdit> removals)
    {
        string[] left = [.. text.Select(point => IdentifierPoints.IsInvisible(point) ? string.Empty : point)];
        for (var at = 0; at < text.Length; at++)
        {
            Array.Fill(left, string.Empty, at, SanitizationMarkers.WidthAtStart(text.AsSpan(at)));
        }

        removals.ForEach(edit => Array.Fill(left, string.Empty, edit.Start, edit.End - edit.Start));
        return left;
    }

    /// <summary>Whether the removals in the address leave a word of it after the first of them, or before it with an at sign from there on, as an at sign before it may be of another address.</summary>
    private static bool Parted(string[] text, string[] left, List<SanitizationEdit> removals, (int Start, int End) address) =>
        removals.Find(edit => edit.Start < address.End && address.Start < edit.End) is { } first
        && (HasWord(left[Math.Min(first.End, address.End)..address.End])
            || (HasWord(left[address.Start..Math.Max(first.Start, address.Start)]) && Array.Exists(text[first.Start..address.End], IdentifierWords.IsAt)));

    private static bool HasWord(string[] left) => Array.Exists(left, point => point.Length > 0 && IdentifierPoints.IsWord(point));

    /// <summary>The edit, when it is a removal, from the first start to the last end of what it touches, with the addresses; any other edit as it came.</summary>
    private static SanitizationEdit Reached(SanitizationEdit edit, List<Marked> spans)
    {
        if (edit.Marker is null)
        {
            return edit;
        }

        var (start, end) = (edit.Start, edit.End);
        foreach (var whole in spans.Where(span => span.Start < edit.End && edit.Start < span.End).Select(span => span.Whole))
        {
            (start, end) = (Math.Min(start, whole.Start), Math.Max(end, whole.End));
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

    /// <summary>An occurrence, or an address a removal parts, which is what a removal touches, and the whole it then takes, with the addresses it is in.</summary>
    private readonly record struct Marked(int Start, int End, (int Start, int End) Whole);
}
