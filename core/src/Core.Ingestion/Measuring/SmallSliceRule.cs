namespace Core.Ingestion.Measuring;

/// <summary>
/// What of a table of counts may be shown. A count above zero and below the limit of the domain could point at one item, so it is too small and hides; zero points at none and shows.
/// When any part hides, the total hides too, since the total less the parts shown would give back the part hidden. A table of the domain whole is the sum of the tables of its batches,
/// and a part of it hides as well when that part is too small in any batch, since the domain less the other batches would give back the part hidden in the batch.
/// </summary>
public static class SmallSliceRule
{
    /// <summary>The parts and the total that may be shown, a part or a total hidden as none.</summary>
    /// <param name="parts">The counts of the table, none of them negative.</param>
    /// <param name="limit">The limit of the small slice of the domain, one at least.</param>
    public static SlicedCounts Of(IReadOnlyList<long> parts, int limit)
    {
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        if (parts.Any(count => count < 0))
        {
            throw new ArgumentOutOfRangeException(nameof(parts), "A count is never negative.");
        }

        var shown = parts.Select(count => IsSmall(count, limit) ? null : (long?)count).ToArray();
        return new SlicedCounts(shown, shown.Contains(null) ? null : parts.Sum());
    }

    /// <summary>The parts and the total of the domain that may be shown, out of the counts of each of its batches.</summary>
    /// <param name="batches">The counts of each batch, all of the width given and none of them negative.</param>
    /// <param name="width">How many parts the table has.</param>
    /// <param name="limit">The limit of the small slice of the domain, one at least.</param>
    public static SlicedCounts OfBatches(IReadOnlyList<IReadOnlyList<long>> batches, int width, int limit)
    {
        ArgumentNullException.ThrowIfNull(batches);
        if (batches.Any(batch => batch.Count != width))
        {
            throw new ArgumentException("Every batch has the width of the table.", nameof(batches));
        }

        var sums = Enumerable.Range(0, width).Select(part => batches.Sum(batch => batch[part])).ToArray();
        var cut = Of(sums, limit);
        var shown = cut.Parts.Select((count, part) => batches.Any(batch => IsSmall(batch[part], limit)) ? null : count).ToArray();
        return new SlicedCounts(shown, shown.Contains(null) ? null : cut.Total);
    }

    private static bool IsSmall(long count, int limit) => count > 0 && count < limit;
}
