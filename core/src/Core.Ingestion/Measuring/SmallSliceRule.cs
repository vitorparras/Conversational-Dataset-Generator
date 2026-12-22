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

    /// <summary>
    /// Whether a count may show beside one another screen shows of nearly the same items, as the items read twice beside the items measured (0088): only when the two are the same or apart by
    /// the limit, so that subtracting one screen from the other never gives back a count too small. A count the other screen hides, or none there, leaves nothing to subtract from.
    /// </summary>
    /// <param name="count">The count of this screen.</param>
    /// <param name="elsewhere">The count of the other screen, or none when it has none.</param>
    /// <param name="limit">The limit of the small slice of the domain, one at least.</param>
    public static bool ShowsBeside(long count, long? elsewhere, int limit)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        if (elsewhere is not { } other || (other > 0 && other < limit))
        {
            return true;
        }

        var apart = Math.Abs(count - other);
        return apart == 0 || apart >= limit;
    }

    /// <summary>The parts and the total that may be shown when the total is known elsewhere, as a campaign tells how many items it has: what hides takes the smallest parts shown along until it reaches the limit.</summary>
    /// <param name="parts">The counts of the table, none of them negative.</param>
    /// <param name="limit">The limit of the small slice of the domain, one at least.</param>
    public static SlicedCounts WithTotalKnown(IReadOnlyList<long> parts, int limit) => Along(parts, Of(parts, limit).Parts, limit, [parts]);

    /// <summary>
    /// The parts and the total of the domain that may be shown, out of the counts of each of its batches, each with its total known: a part hidden in any batch hides from the domain, and what
    /// hides in the domain takes the smallest parts shown along.
    /// </summary>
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
        var cuts = batches.Select(batch => WithTotalKnown(batch, limit)).ToArray();
        var shown = Of(sums, limit).Parts.Select((count, part) => cuts.Any(cut => cut.Parts[part] is null) ? null : count).ToArray();
        return Along(sums, shown, limit, [sums, .. batches]);
    }

    // The total less the parts shown gives back the sum of what hides, so the smallest part shown above zero hides too until that sum reaches the limit or nothing is left to take.
    private static SlicedCounts Along(IReadOnlyList<long> parts, IReadOnlyList<long?> cut, int limit, IReadOnlyList<IReadOnlyList<long>> tables)
    {
        var shown = cut.ToArray();
        while (shown.Contains(null) && parts.Where((_, part) => shown[part] is null).Sum() < limit && shown.Any(count => count > 0))
        {
            shown[Array.IndexOf(shown, shown.Where(count => count > 0).Min())] = null;
        }

        int[] along = [.. Enumerable.Range(0, shown.Length).Where(part => shown[part] is null && tables.All(table => !IsSmall(table[part], limit)))];
        return new SlicedCounts(shown, shown.Contains(null) ? null : parts.Sum()) { Along = along };
    }

    private static bool IsSmall(long count, int limit) => count > 0 && count < limit;
}
