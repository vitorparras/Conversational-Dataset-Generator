namespace Core.Ingestion.Measuring;

/// <summary>
/// What of a table of counts may be shown. A count above zero and below the limit of the domain could point at one item, so it is too small and hides; zero points at none and shows.
/// When any part hides, the total hides too, since the total less the parts shown would give back the part hidden.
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

        var shown = parts.Select(count => count > 0 && count < limit ? null : (long?)count).ToArray();
        return new SlicedCounts(shown, shown.Contains(null) ? null : parts.Sum());
    }
}
