using System.Numerics;

namespace Core.Agreement;

/// <summary>Measures how much a campaign coincides on the set of categories beyond what chance would give, whoever is missing from each item.</summary>
public static class AlphaMeasure
{
    /// <exception cref="ArgumentException">The readings are refused by the observed agreement.</exception>
    public static CampaignAlpha Of(IReadOnlyCollection<ItemReading> readings, ReplicatedCounting counting)
    {
        var measured = MeasuredItems.Select(readings, counting);
        return new CampaignAlpha(
            measured.Base,
            [.. measured.Items.CountBy(item => item.Count).OrderBy(items => items.Key).Select(items => new ItemsOfReadings(items.Key, items.Value))],
            Coefficient(AgreementKind.SetTotal, CreditFunction.Equality, measured.Items, PairCredit.EqualSets),
            Coefficient(AgreementKind.SetPartial, CreditFunction.Jaccard, measured.Items, PairCredit.Overlap));
    }

    private static AlphaCoefficient Coefficient(
        AgreementKind kind, CreditFunction function, IReadOnlyList<IReadOnlyList<ItemReading>> items, Func<ReadingPair, Fraction> credit)
    {
        var convention = new AgreementConvention(kind, function, ItemCredit.MeanOfPairsPerReading);
        return items.Count == 0 ? new AlphaCoefficient(convention, null, null) : new AlphaCoefficient(convention, Observed(items, credit), Chance(items, credit));
    }

    private static Fraction Observed(IReadOnlyList<IReadOnlyList<ItemReading>> items, Func<ReadingPair, Fraction> credit)
    {
        var credits = Fraction.Sum(items.Select(item => PairCredit.Mean(item, credit).Times(item.Count)));
        return PairCredit.Full.Minus(credits.DividedBy(items.Sum(item => item.Count)));
    }

    /// <summary>The mean distance between any two readings, one of each distinct set standing for all the equal ones.</summary>
    private static Fraction Chance(IReadOnlyList<IReadOnlyList<ItemReading>> items, Func<ReadingPair, Fraction> credit)
    {
        var sets = items.SelectMany(item => item).GroupBy(reading => reading.Categories.ToHashSet(), HashSet<string>.CreateSetComparer()).Select(set => set.ToList()).ToList();
        var distances = sets.SelectMany((first, index) => sets.Skip(index + 1).Select(second =>
            PairCredit.Full.Minus(credit(new ReadingPair(first[0], second[0]))).Times((BigInteger)first.Count * second.Count)));
        BigInteger readings = items.Sum(item => item.Count);
        return Fraction.Sum(distances).Times(2).DividedBy(readings * (readings - 1));
    }
}
