namespace Core.Agreement;

/// <summary>The credit of a pair of readings, and of an item by the mean of its pairs: the one arithmetic every measure shares.</summary>
internal static class PairCredit
{
    public static readonly Fraction None = Fraction.Of(0, 1);
    public static readonly Fraction Full = Fraction.Of(1, 1);

    public static Fraction Whole(bool agrees) => agrees ? Full : None;

    public static Fraction EqualSets(ReadingPair pair) => Whole(pair.First.Categories.ToHashSet().SetEquals(pair.Second.Categories));

    public static Fraction Overlap(ReadingPair pair) =>
        Fraction.Of(pair.First.Categories.Intersect(pair.Second.Categories).Count(), pair.First.Categories.Union(pair.Second.Categories).Count());

    /// <summary>One less the disagreement observed over the one of chance; none when chance alone gives no disagreement.</summary>
    public static Fraction? Corrected(Fraction observed, Fraction chance) => chance.Numerator.IsZero ? null : Full.Minus(observed.DividedBy(chance));

    /// <summary>The mean of the pairs of an item; a pair without a credit is no pair to compare.</summary>
    public static Fraction Mean(IReadOnlyList<ItemReading> item, Func<ReadingPair, Fraction?> credit)
    {
        var credits = ReadingPair.Of(item).Select(credit).OfType<Fraction>().ToList();
        return Fraction.Sum(credits).DividedBy(credits.Count);
    }

    public static ObservedAgreement Observed(
        AgreementKind kind, CreditFunction function, IReadOnlyCollection<IReadOnlyList<ItemReading>> items, Func<ReadingPair, Fraction?> credit) =>
        new(new AgreementConvention(kind, function, ItemCredit.MeanOfPairs), Fraction.Sum(items.Select(item => Mean(item, credit))), items.Count);
}
