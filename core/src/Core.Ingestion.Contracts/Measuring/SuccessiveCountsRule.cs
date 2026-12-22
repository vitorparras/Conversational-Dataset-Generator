namespace Core.Ingestion.Contracts.Measuring;

/// <summary>
/// When counts already published may give way to newer ones. A part that changed by less than the limit of the small slice would tell, by the difference between the two readings, the few
/// items that changed it; so the published ones stay until every part is the same or changed by the limit at least, and some part changed.
/// </summary>
public static class SuccessiveCountsRule
{
    /// <summary>Whether the counts read are published: the first reading is, and a later one when it may take the place of the published.</summary>
    /// <param name="published">The parts as they were last published, or none before the first reading.</param>
    /// <param name="current">The same parts, in the same order, as they are now.</param>
    /// <param name="limit">The limit of the small slice of the domain, one at least.</param>
    public static bool Publishes(IReadOnlyList<long>? published, IReadOnlyList<long> current, int limit) => published is null || Replaces(published, current, limit);

    /// <summary>Whether the newer counts may take the place of the published ones.</summary>
    /// <param name="published">The parts as they were last published.</param>
    /// <param name="current">The same parts, in the same order, as they are now.</param>
    /// <param name="limit">The limit of the small slice of the domain, one at least.</param>
    public static bool Replaces(IReadOnlyList<long> published, IReadOnlyList<long> current, int limit)
    {
        ArgumentNullException.ThrowIfNull(published);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        if (published.Count != current.Count)
        {
            throw new ArgumentException("The two readings have the same parts.", nameof(current));
        }

        var changes = published.Zip(current, (before, now) => Math.Abs(now - before)).ToList();
        return changes.TrueForAll(change => change == 0 || change >= limit) && changes.Exists(change => change > 0);
    }
}
