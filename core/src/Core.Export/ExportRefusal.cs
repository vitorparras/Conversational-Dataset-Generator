namespace Core.Export;

/// <summary>One reason the export is refused, in codes and counts: never the batch, the origin or the number of an item.</summary>
/// <param name="Kind">What stops it.</param>
public sealed record ExportRefusal(ExportRefusalKind Kind)
{
    /// <summary>What the refusal is about: the label, the versions, the conditions, the limits missing or the category.</summary>
    public IReadOnlyList<string> Names { get; init; } = [];

    /// <summary>Where it was found: the codes of the items, or the categories that differ.</summary>
    public IReadOnlyList<string> Details { get; init; } = [];

    /// <summary>The value found; none when the kind has none.</summary>
    public decimal? Measured { get; init; }

    /// <summary>The limit it was held against; none when the kind has none.</summary>
    public int? Limit { get; init; }
}
