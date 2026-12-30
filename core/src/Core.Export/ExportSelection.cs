namespace Core.Export;

/// <summary>What would leave of a campaign, what stays out and why, and everything that stops it. One stopped before the selection was made has only the refusals.</summary>
public sealed record ExportSelection
{
    /// <summary>What stops the export; none when it may leave.</summary>
    public IReadOnlyList<ExportRefusal> Refusals { get; init; } = [];

    /// <summary>The version of the taxonomy the set leaves under.</summary>
    public required string Version { get; init; }

    /// <summary>The codes of the items that leave, in their order.</summary>
    public IReadOnlyList<string> Items { get; init; } = [];

    /// <summary>The codes, in their order, of the items that ended with no decision: only their readings leave, apart and without the text.</summary>
    public IReadOnlyList<string> Undecidable { get; init; } = [];

    /// <summary>The items that stay out, by reason; one stricter than what the contract covers is counted only as such.</summary>
    public IReadOnlyList<ExportCount> LeftOut { get; init; } = [];

    /// <summary>The annotations of a span left behind by a new text, which stay out.</summary>
    public int StaleSpans { get; init; }

    /// <summary>The items of each category of the version, in its order, the ones with none included.</summary>
    public IReadOnlyList<ExportCount> Categories { get; init; } = [];

    /// <summary>Whether the counts of the categories add up to more than the items, since one item may have more than one.</summary>
    public bool CategoriesExceedItems => Categories.Sum(category => (long)category.Items) > Items.Count;

    /// <summary>How many times the largest category is the smallest; none when some category has no item.</summary>
    public decimal? Ratio { get; init; }

    /// <summary>The condition the whole set is used under, the strictest among the items that leave, whole or only by their readings; none when none leaves.</summary>
    public string? Condition { get; init; }

    /// <summary>The digest of what would leave, which changes with anything that would; none when the selection was not made.</summary>
    public string? Digest { get; init; }
}
