namespace Core.Agreement;

/// <summary>Whether the set a campaign made is ready to be used (docs/requisitos/016-metricas-recalculaveis.md): what was not checked is a no.</summary>
public static class ReadinessRule
{
    public static Readiness Of(ReadinessFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var counts = ReadinessCounts.Of(facts);

        // With no item left in the set there is nothing to check.
        var any = facts.Items is { } items && items.Any(item => item.State is not ItemReadiness.Excluded);
        return new Readiness
        {
            Closed = facts.Closed is true,
            EveryReading = any && counts.Unread + counts.Partial == 0,
            NoneOpen = any && counts.Open == 0,
            EveryReason = any && !counts.Excluded.ContainsKey(ReadinessCounts.Unstated),
            Measured = facts.Measured is true,
            Counts = counts,
        };
    }
}
