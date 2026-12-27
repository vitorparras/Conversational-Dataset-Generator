namespace Core.Agreement;

/// <summary>The items that enter the measures, each with its readings, and the count of what stayed out.</summary>
public sealed record MeasuredItems(AgreementBase Base, IReadOnlyList<IReadOnlyList<ItemReading>> Items)
{
    /// <exception cref="ArgumentException">A person reads an item twice, the readings of an item name different first occurrences, or a principal is missing from a decision, present without one or out of its categories.</exception>
    public static MeasuredItems Select(IReadOnlyCollection<ItemReading> readings, ReplicatedCounting counting)
    {
        var items = readings.Where(reading => reading.Item is not null).GroupBy(reading => reading.Item).Select(item => item.ToList()).ToList();
        if (items.Exists(item => item.DistinctBy(reading => reading.Person).Count() != item.Count))
        {
            throw new ArgumentException("An item has two readings of the same person.", nameof(readings));
        }

        if (items.Exists(item => item.DistinctBy(reading => reading.FirstOccurrence).Count() != 1))
        {
            throw new ArgumentException("The readings of an item name more than one first occurrence.", nameof(readings));
        }

        if (readings.Any(reading => reading.Principal is null != IsUndecided(reading)))
        {
            throw new ArgumentException("A reading has a principal exactly when it is decided.", nameof(readings));
        }

        if (readings.Any(reading => reading.Principal is not null && !reading.Categories.Contains(reading.Principal)))
        {
            throw new ArgumentException("The principal of a reading is not among its categories.", nameof(readings));
        }

        var compared = items.Where(item => item.Count > 1).ToList();
        var kept = counting == ReplicatedCounting.Every ? compared : [.. compared.GroupBy(Message).Select(Representative)];
        var decided = kept.Where(item => !item.Exists(IsUndecided)).ToList();
        return new MeasuredItems(
            new AgreementBase(
                counting,
                decided.Count,
                SingleReading: items.Count - compared.Count,
                Undecided: kept.Count - decided.Count,
                Replicated: compared.Count - kept.Count,
                WholeMaterial: readings.Count(reading => reading.Item is null)),
            decided);
    }

    private static bool IsUndecided(ItemReading reading) => reading.Categories.Count == 0;

    /// <summary>The first occurrence carries its own number or none, so both name the message.</summary>
    private static long? Message(List<ItemReading> item) => item[0].FirstOccurrence ?? item[0].Item;

    private static List<ItemReading> Representative(IEnumerable<List<ItemReading>> occurrences) => occurrences.MinBy(item => item[0].Item)!;
}
