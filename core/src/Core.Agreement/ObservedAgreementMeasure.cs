namespace Core.Agreement;

/// <summary>Measures how much the readings of a campaign coincide, over the set of categories and, apart, over the principal.</summary>
public static class ObservedAgreementMeasure
{
    private static readonly Fraction None = Fraction.Of(0, 1);
    private static readonly Fraction Full = Fraction.Of(1, 1);

    /// <summary>The agreement of the readings, in whatever order they come.</summary>
    /// <exception cref="ArgumentException">A person reads an item twice, the readings of an item name different first occurrences, or a principal is missing from a decision, present without one or out of its categories.</exception>
    public static CampaignAgreement Of(IReadOnlyCollection<ItemReading> readings, ReplicatedCounting counting)
    {
        var measured = MeasuredItems.Select(readings, counting);
        return new CampaignAgreement(
            measured.Base,
            Observed(AgreementKind.SetTotal, CreditFunction.Equality, measured.Items, EqualSets),
            Observed(AgreementKind.SetPartial, CreditFunction.Jaccard, measured.Items, Overlap),
            Principal(measured.Items));
    }

    private static PrincipalAgreement Principal(IReadOnlyList<IReadOnlyList<ItemReading>> items)
    {
        var comparable = items.Where(item => Pairs(item).Any(SameOrigin)).ToList();
        return new PrincipalAgreement(
            Observed(AgreementKind.Principal, CreditFunction.Equality, comparable, EqualPrincipals),
            Tied: comparable.Count(item => item.Any(reading => reading.PrincipalDerived)),
            ChosenAgainstTied: items.Count - comparable.Count);
    }

    /// <summary>The credits of the items added up; a pair without a credit is no pair to compare.</summary>
    private static ObservedAgreement Observed(
        AgreementKind kind, CreditFunction function, IReadOnlyList<IReadOnlyList<ItemReading>> items, Func<ReadingPair, Fraction?> credit)
    {
        var credits = items.Select(item => Mean([.. Pairs(item).Select(credit).OfType<Fraction>()]));
        return new ObservedAgreement(new AgreementConvention(kind, function, ItemCredit.MeanOfPairs), Fraction.Sum(credits), items.Count);
    }

    private static Fraction Mean(IReadOnlyList<Fraction> credits) => Fraction.Sum(credits).DividedBy(credits.Count);

    private static IEnumerable<ReadingPair> Pairs(IReadOnlyList<ItemReading> item) =>
        item.SelectMany((first, index) => item.Skip(index + 1).Select(second => new ReadingPair(first, second)));

    private static Fraction EqualSets(ReadingPair pair) => Whole(pair.First.Categories.ToHashSet().SetEquals(pair.Second.Categories));

    private static Fraction Overlap(ReadingPair pair) =>
        Fraction.Of(pair.First.Categories.Intersect(pair.Second.Categories).Count(), pair.First.Categories.Union(pair.Second.Categories).Count());

    private static bool SameOrigin(ReadingPair pair) => pair.First.PrincipalDerived == pair.Second.PrincipalDerived;

    private static Fraction? EqualPrincipals(ReadingPair pair) => SameOrigin(pair) ? Whole(pair.First.Principal == pair.Second.Principal) : null;

    private static Fraction Whole(bool agrees) => agrees ? Full : None;

    private sealed record ReadingPair(ItemReading First, ItemReading Second);
}
