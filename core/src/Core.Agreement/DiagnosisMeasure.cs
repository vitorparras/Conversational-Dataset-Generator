namespace Core.Agreement;

/// <summary>Takes apart what the observed agreement adds up: by category, by two categories exchanged and by person.</summary>
internal static class DiagnosisMeasure
{
    public static Diagnosis Of(IReadOnlyCollection<ItemReading> readings, CampaignConventions conventions)
    {
        var items = MeasuredItems.Select(readings, conventions.ReplicatedCounting).Items;
        List<Use> uses = [.. items.SelectMany(UsesOf)];
        return new Diagnosis(
            [.. conventions.Categories.Union(uses.Select(use => use.Category), StringComparer.Ordinal).Order(StringComparer.Ordinal).GroupJoin(uses, category => category, use => use.Category, Company)],
            [
                .. items.SelectMany(SwapsOf).CountBy(swap => swap).Select(swap => new CategorySwap(swap.Key.First, swap.Key.Second, swap.Value))
                    .OrderBy(swap => swap.First, StringComparer.Ordinal).ThenBy(swap => swap.Second, StringComparer.Ordinal)
            ],
            [
                .. uses.GroupBy(use => use.Person).OrderBy(person => person.Key, StringComparer.Ordinal)
                    .Select(person => new PersonCompany(person.Key, [.. person.GroupBy(use => use.Category).OrderBy(use => use.Key, StringComparer.Ordinal).Select(use => Company(use.Key, use))]))
            ]);
    }

    private static CategoryCompany Company(string category, IEnumerable<Use> uses)
    {
        List<Use> all = [.. uses];
        return new CategoryCompany(category, all.DistinctBy(use => use.Item).Count(), all.Count, Fraction.Sum(all.Select(use => use.Followed)));
    }

    private static IEnumerable<Use> UsesOf(IReadOnlyList<ItemReading> item) =>
        from reading in item
        from category in reading.Categories.Distinct()
        select new Use(reading.Item, reading.Person, category, Fraction.Of(item.Count(other => other.Person != reading.Person && other.Categories.Contains(category)), item.Count - 1));

    // Each two categories once by item, however many of its pairs of readings exchanged them.
    private static IEnumerable<(string First, string Second)> SwapsOf(IReadOnlyList<ItemReading> item) =>
        ReadingPair.Of(item).Where(pair => pair.SameOrigin && pair.First.Principal != pair.Second.Principal)
            .Select(pair => string.CompareOrdinal(pair.First.Principal, pair.Second.Principal) < 0 ? (pair.First.Principal!, pair.Second.Principal!) : (pair.Second.Principal!, pair.First.Principal!))
            .Distinct();

    private sealed record Use(long? Item, string Person, string Category, Fraction Followed);
}
