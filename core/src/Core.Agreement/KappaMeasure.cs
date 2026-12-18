namespace Core.Agreement;

/// <summary>Measures how much two people coincide on the principal beyond what chance would give.</summary>
public static class KappaMeasure
{
    /// <summary>The coefficient of two people, or the condition that what was asked does not meet.</summary>
    /// <exception cref="ArgumentException">The readings are refused by the observed agreement.</exception>
    public static KappaOutcome Of(IReadOnlyCollection<ItemReading> readings, ReplicatedCounting counting, KappaRequest request)
    {
        if (request.Kind != AgreementKind.Principal)
        {
            return new KappaOutcome(null, KappaRefusal.NotThePrincipal);
        }

        return request.People.Distinct().Order(StringComparer.Ordinal).ToList() is [var first, var second]
            ? new KappaOutcome(Between(MeasuredItems.Select(readings, counting), first, second), null)
            : new KappaOutcome(null, KappaRefusal.NotTwoPeople);
    }

    /// <summary>One coefficient for each two people that read an item together, in the order of their codes.</summary>
    /// <exception cref="ArgumentException">The readings are refused by the observed agreement.</exception>
    public static IReadOnlyList<PairKappa> OfEachPair(IReadOnlyCollection<ItemReading> readings, ReplicatedCounting counting)
    {
        var measured = MeasuredItems.Select(readings, counting);
        var people = measured.Items.SelectMany(item => item).Select(reading => reading.Person).Distinct().Order(StringComparer.Ordinal).ToList();
        return
        [
            .. people.SelectMany((first, index) => people.Skip(index + 1).Select(second => Between(measured, first, second)))
                .Where(kappa => kappa.Observed.Items + kappa.ChosenAgainstTied > 0),
        ];
    }

    private static PairKappa Between(MeasuredItems measured, string first, string second)
    {
        var shared = measured.Items
            .Where(item => item.Any(reading => reading.Person == first) && item.Any(reading => reading.Person == second))
            .Select(item => new ReadingPair(item.First(reading => reading.Person == first), item.First(reading => reading.Person == second)))
            .ToList();
        var compared = shared.Where(pair => pair.SameOrigin).ToList();
        var agreed = compared.Count(pair => pair.First.Principal == pair.Second.Principal);
        return new PairKappa(
            measured.Base,
            Use(first, compared.Select(pair => pair.First)),
            Use(second, compared.Select(pair => pair.Second)),
            new ObservedAgreement(new AgreementConvention(AgreementKind.Principal, CreditFunction.Equality, ItemCredit.MeanOfPairs), Fraction.Of(agreed, 1), compared.Count),
            ChosenAgainstTied: shared.Count - compared.Count);
    }

    private static PersonUse Use(string person, IEnumerable<ItemReading> readings) =>
        new(person, [.. readings.CountBy(reading => reading.Principal!).OrderBy(use => use.Key, StringComparer.Ordinal).Select(use => new CategoryUse(use.Key, use.Value))]);
}
