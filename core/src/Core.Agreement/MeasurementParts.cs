namespace Core.Agreement;

/// <summary>The counts one measurement of a campaign is weighed against the next by: each must stay the same or change by the limit of the small slice, or the two tell what one alone hides.</summary>
public static class MeasurementParts
{
    /// <summary>
    /// For each way of counting the replicated messages, the items measured, the ones measured without the suggestions accepted, and the difference between the two, always in this order. Then, for each person
    /// with items to come back, in the order of their codes, the ones not read again, the ones compared, the ones compared without the suggestions accepted, and the difference between these two.
    /// </summary>
    public static IReadOnlyList<int> Of(IReadOnlyCollection<ItemReading> readings, CampaignConventions conventions)
    {
        List<ItemReading> first = [.. readings.Where(reading => !reading.SecondPass)];
        return
        [
            .. new[] { ReplicatedCounting.Once, ReplicatedCounting.Every }.SelectMany(counting => Counted(first, counting)),
            .. ConsistencyMeasure.Of(readings, conventions).SelectMany(Counted),
        ];
    }

    /// <summary>How many of the items measured diverged, whatever was resolved after.</summary>
    /// <param name="readings">The readings of the campaign.</param>
    /// <param name="counting">How the replicated messages count.</param>
    /// <param name="diverge">Whether the two readings of an item diverge.</param>
    public static int Diverged(IReadOnlyCollection<ItemReading> readings, ReplicatedCounting counting, Func<ItemReading, ItemReading, bool> diverge) =>
        MeasuredItems.Select([.. readings.Where(reading => !reading.SecondPass)], counting).Items.Count(item => diverge(item[0], item[1]));

    private static int[] Counted(PersonConsistency person)
    {
        var (all, withoutAccepted) = (person.All.Base.Items, person.WithoutAccepted.Base.Items);
        return [person.NotReturned, all, withoutAccepted, all - withoutAccepted];
    }

    private static int[] Counted(IReadOnlyCollection<ItemReading> readings, ReplicatedCounting counting)
    {
        var all = Items(readings, counting);
        var withoutAccepted = Items([.. readings.Where(reading => reading.Provenance != ReadingProvenance.Accepted)], counting);
        return [all, withoutAccepted, all - withoutAccepted];
    }

    private static int Items(IReadOnlyCollection<ItemReading> readings, ReplicatedCounting counting) => MeasuredItems.Select(readings, counting).Base.Items;
}
