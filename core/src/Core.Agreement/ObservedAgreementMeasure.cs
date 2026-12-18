namespace Core.Agreement;

/// <summary>Measures how much the readings of a campaign coincide, over the set of categories and, apart, over the principal.</summary>
public static class ObservedAgreementMeasure
{
    /// <summary>The agreement of the readings, in whatever order they come.</summary>
    /// <exception cref="ArgumentException">A person reads an item twice, the readings of an item name different first occurrences, or a principal is missing from a decision, present without one or out of its categories.</exception>
    public static CampaignAgreement Of(IReadOnlyCollection<ItemReading> readings, ReplicatedCounting counting)
    {
        var measured = MeasuredItems.Select(readings, counting);
        return new CampaignAgreement(
            measured.Base,
            PairCredit.Observed(AgreementKind.SetTotal, CreditFunction.Equality, measured.Items, PairCredit.EqualSets),
            PairCredit.Observed(AgreementKind.SetPartial, CreditFunction.Jaccard, measured.Items, PairCredit.Overlap),
            Principal(measured.Items));
    }

    private static PrincipalAgreement Principal(IReadOnlyList<IReadOnlyList<ItemReading>> items)
    {
        var comparable = items.Where(item => ReadingPair.Of(item).Any(pair => pair.SameOrigin)).ToList();
        return new PrincipalAgreement(
            PairCredit.Observed(AgreementKind.Principal, CreditFunction.Equality, comparable, EqualPrincipals),
            Tied: comparable.Count(item => item.Any(reading => reading.PrincipalDerived)),
            ChosenAgainstTied: items.Count - comparable.Count);
    }

    private static Fraction? EqualPrincipals(ReadingPair pair) => pair.SameOrigin ? PairCredit.Whole(pair.First.Principal == pair.Second.Principal) : null;
}
