namespace Core.Export;

/// <summary>Holds what would leave now against what was asked for, so that a set is never smaller or other than the one somebody approved.</summary>
public static class ExportComparison
{
    /// <summary>The items that leave.</summary>
    public const string Items = "items";

    /// <summary>The items that ended with no decision.</summary>
    public const string Undecidable = "undecidable";

    /// <summary>The annotations of a span left behind by a new text.</summary>
    public const string StaleSpans = "stale_spans";

    /// <summary>The same counts of another content: a text, a reading, a condition or a limit changed.</summary>
    public const string Content = "content";

    /// <summary>What is not as asked; none when the two are of the same set.</summary>
    /// <param name="asked">The selection asked for.</param>
    /// <param name="found">The one made of what is recorded now.</param>
    public static IReadOnlyList<ExportDifference> Of(ExportSelection asked, ExportSelection found)
    {
        ArgumentNullException.ThrowIfNull(asked);
        ArgumentNullException.ThrowIfNull(found);
        if (asked.Digest is not null && asked.Digest == found.Digest)
        {
            return [];
        }

        ExportDifference[] counts =
        [
            new(Items, asked.Items.Count, found.Items.Count),
            new(Undecidable, asked.Undecidable.Count, found.Undecidable.Count),
            new(StaleSpans, asked.StaleSpans, found.StaleSpans),
            .. Named(asked.LeftOut, found.LeftOut),
            .. Named(asked.Categories, found.Categories)
        ];
        var changed = counts.Where(count => count.Asked != count.Found).ToArray();
        return changed.Length > 0 ? changed : [new ExportDifference(Content, asked.Items.Count, found.Items.Count)];
    }

    private static IEnumerable<ExportDifference> Named(IReadOnlyList<ExportCount> asked, IReadOnlyList<ExportCount> found) =>
        asked.Concat(found).Select(count => count.Name).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .Select(name => new ExportDifference(name, CountOf(asked, name), CountOf(found, name)));

    private static int CountOf(IReadOnlyList<ExportCount> counts, string name) => counts.Where(count => count.Name == name).Sum(count => count.Items);
}
