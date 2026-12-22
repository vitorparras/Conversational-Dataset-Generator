namespace Core.Ingestion.Measuring;

/// <summary>A table of counts as it may be shown: each part, or none when it is too small, and the total, or none when any part is hidden.</summary>
/// <param name="Parts">The counts in the order they were given.</param>
/// <param name="Total">The sum of the parts, when every part shows.</param>
public sealed record SlicedCounts(IReadOnlyList<long?> Parts, long? Total)
{
    /// <summary>The places of the parts hidden though not too small, taken along with one that is so that a total known elsewhere does not give it back.</summary>
    public IReadOnlyList<int> Along { get; init; } = [];
}
