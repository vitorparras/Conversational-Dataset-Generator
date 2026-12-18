using System.Globalization;
using Core.Persistence.Content.Reading;

namespace Core.Host.Marking;

/// <summary>
/// The material cut in blocks of a fixed size (P22, decision 0051): in the order of the material or the reverse, narrowed to one author when asked, and the search over the items it
/// shows (P23), up to a limit of texts opened at a time, which says how many times the term was found in each block. Nothing here reads: it works on the outline and on the texts the reader opened.
/// </summary>
internal static class MaterialBlocks
{
    /// <summary>How many items a block holds: four messages fit the screen of 1366x768 (P22).</summary>
    internal const int Size = 4;

    /// <summary>How many texts one search opens at most, each a reading recorded.</summary>
    internal const int SearchLimit = 200;

    /// <summary>The items in the order asked, the newest first when asked, and only those of the author given when one is.</summary>
    /// <param name="parts">The items of the material, in its order.</param>
    /// <param name="newestFirst">Whether the order is reversed.</param>
    /// <param name="author">The marker of the author whose items are kept; null keeps them all.</param>
    internal static IReadOnlyList<MaterialPart> Ordered(IReadOnlyList<MaterialPart> parts, bool newestFirst, string? author)
    {
        ArgumentNullException.ThrowIfNull(parts);
        var kept = parts.Where(part => author is null || string.Equals(part.Structure?.AuthorMarker, author, StringComparison.Ordinal));
        return [.. newestFirst ? kept.Reverse() : kept];
    }

    /// <summary>How many blocks the items fill; one when there is none, so that the screen always says where it is.</summary>
    internal static int CountOf(int items) => Math.Max(1, (items + Size - 1) / Size);

    /// <summary>The block that holds the item; the first when the items shown do not hold it.</summary>
    internal static int BlockOf(IReadOnlyList<MaterialPart> parts, long item)
    {
        ArgumentNullException.ThrowIfNull(parts);
        var at = parts.ToList().FindIndex(part => part.ItemId == item);
        return at < 0 ? 1 : (at / Size) + 1;
    }

    /// <summary>The first block that holds any of the items; nothing when the items shown hold none of them.</summary>
    internal static int? FirstOf(IReadOnlyList<MaterialPart> parts, IReadOnlySet<string> items)
    {
        ArgumentNullException.ThrowIfNull(parts);
        var at = parts.ToList().FindIndex(part => items.Contains(part.ItemId.ToString(CultureInfo.InvariantCulture)));
        return at < 0 ? null : (at / Size) + 1;
    }

    /// <summary>Whether the items hold more texts than one search opens; an emptied item is not opened, so it does not count.</summary>
    internal static bool IsPastOneSearch(IReadOnlyList<MaterialPart> parts) => TextsOf(parts) > SearchLimit;

    /// <summary>The first and the last block one search opens: every one when the limit holds them, or else as many whole ones as it holds from the block given.</summary>
    internal static (int First, int Last) Reach(IReadOnlyList<MaterialPart> parts, int block)
    {
        var count = CountOf(parts.Count);
        if (!IsPastOneSearch(parts))
        {
            return (1, count);
        }

        var (last, texts) = (block, TextsOf(In(parts, block)));
        while (last < count && texts + TextsOf(In(parts, last + 1)) is var more and <= SearchLimit)
        {
            (last, texts) = (last + 1, more);
        }

        return (block, last);
    }

    /// <summary>The items of the block given, counted from one.</summary>
    internal static IReadOnlyList<MaterialPart> In(IReadOnlyList<MaterialPart> parts, int block) => [.. parts.Skip((block - 1) * Size).Take(Size)];

    /// <summary>The markers of the authors of the material, each once, in the order they first speak.</summary>
    internal static IReadOnlyList<string> AuthorsOf(IReadOnlyList<MaterialPart> parts) =>
        [.. parts.Select(part => part.Structure?.AuthorMarker).OfType<string>().Distinct(StringComparer.Ordinal)];

    private static int TextsOf(IReadOnlyList<MaterialPart> parts) => parts.Count(part => !part.Emptied);

    /// <summary>How many times the term was found in each block, the items read by their identifier; an item not read counts nothing.</summary>
    internal static IReadOnlyList<int> FoundByBlock(IReadOnlyList<MaterialPart> parts, IReadOnlyDictionary<long, string> texts, string term) =>
        [.. Enumerable.Range(1, CountOf(parts.Count)).Select(block => In(parts, block).Sum(part => texts.TryGetValue(part.ItemId, out var text) ? Pieces(text, term).Count(piece => piece.Found) : 0))];

    /// <summary>The text cut where the term is found, case aside, so that the screen marks each finding; the whole text, unmarked, when no term is given.</summary>
    internal static IReadOnlyList<(string Text, bool Found)> Pieces(string text, string? term)
    {
        ArgumentNullException.ThrowIfNull(text);
        var pieces = new List<(string, bool)>();
        var from = 0;
        for (var at = string.IsNullOrEmpty(term) ? -1 : text.IndexOf(term, StringComparison.OrdinalIgnoreCase); at >= 0; at = text.IndexOf(term, from, StringComparison.OrdinalIgnoreCase))
        {
            if (at > from)
            {
                pieces.Add((text[from..at], false));
            }

            pieces.Add((text.Substring(at, term!.Length), true));
            from = at + term.Length;
        }

        if (from < text.Length || pieces.Count == 0)
        {
            pieces.Add((text[from..], false));
        }

        return pieces;
    }

    /// <summary>What the pieces hold between the two limits, in the indexes of the text they cut, each keeping whether it was found.</summary>
    internal static IEnumerable<(string Text, bool Found)> Within(IEnumerable<(string Text, bool Found)> pieces, int from, int until)
    {
        var at = 0;
        foreach (var (text, found) in pieces)
        {
            var (start, end) = (Math.Max(from, at), Math.Min(until, at + text.Length));
            if (start < end)
            {
                yield return (text[(start - at)..(end - at)], found);
            }

            at += text.Length;
        }
    }
}
