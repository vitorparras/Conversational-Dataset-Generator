namespace Core.Agreement.Tests;

/// <summary>What the total, the partial and the principal say of two or more readings (docs/requisitos/013-concordancia-comparavel.md).</summary>
public sealed class ObservedAgreementTests
{
    private static readonly Fraction None = Fraction.Of(0, 1);
    private static readonly Fraction Full = Fraction.Of(1, 1);

    [Fact]
    public void EqualSetsAgreeInBothReadings()
    {
        var measured = Measure(Reading(1, "P1", "a", "b"), Reading(1, "P2", "b", "a"));

        Assert.Equal((Full, Full), (measured.Total.Value, measured.Partial.Value));
    }

    [Fact]
    public void OverlapGivesTheDeclaredCredit()
    {
        var measured = Measure(Reading(1, "P1", "a", "b"), Reading(1, "P2", "a", "b", "c"));

        Assert.Equal((None, Fraction.Of(2, 3)), (measured.Total.Value, measured.Partial.Value));
    }

    [Fact]
    public void ResultCarriesKindFunctionAndDenominator()
    {
        var measured = Measure(Reading(1, "P1", "a"), Reading(1, "P2", "a"));

        Assert.Equal(
            [
                (new AgreementConvention(AgreementKind.SetTotal, CreditFunction.Equality, ItemCredit.MeanOfPairs), 1),
                (new AgreementConvention(AgreementKind.SetPartial, CreditFunction.Jaccard, ItemCredit.MeanOfPairs), 1),
                (new AgreementConvention(AgreementKind.Principal, CreditFunction.Equality, ItemCredit.MeanOfPairs), 1),
            ],
            new[] { measured.Total, measured.Partial, measured.Principal.Observed }.Select(observed => (observed.Convention, observed.Items)));
    }

    [Fact]
    public void ItemOfThreeReadingsIsWorthTheMeanOfItsPairs()
    {
        var measured = Measure(Reading(1, "P1", "a"), Reading(1, "P2", "a"), Reading(1, "P3", "a", "b"));

        Assert.Equal((Fraction.Of(1, 3), 1, Fraction.Of(2, 3), 1), (measured.Total.Credit, measured.Total.Items, measured.Partial.Credit, measured.Partial.Items));
    }

    [Fact]
    public void SingleReadingStaysOutAndIsCounted()
    {
        var measured = Measure(Reading(1, "P1", "a"), Reading(1, "P2", "b"), Reading(2, "P1", "a"));

        Assert.Equal((1, 1, None), (measured.Total.Items, measured.Base.SingleReading, measured.Total.Value));
    }

    [Fact]
    public void NothingToCompareHasNoValue()
    {
        var measured = Measure(Reading(1, "P1", "a"));

        Assert.Null(measured.Total.Value);
    }

    [Theory]
    [InlineData(ReplicatedCounting.Once, 1, 1)]
    [InlineData(ReplicatedCounting.Every, 2, 0)]
    public void ReplicatedCountedOnceOrAllIsDeclared(ReplicatedCounting counting, int items, int replicated)
    {
        ItemReading[] readings =
        [
            Reading(1, "P1", "a"), Reading(1, "P2", "a"),
            Reading(2, "P1", "a") with { FirstOccurrence = 1 }, Reading(2, "P2", "b") with { FirstOccurrence = 1 },
        ];

        var measured = ObservedAgreementMeasure.Of(readings, counting);

        Assert.Equal(new AgreementBase(counting, items, SingleReading: 0, Undecided: 0, replicated, WholeMaterial: 0), measured.Base);
    }

    [Fact]
    public void SameSetWithAnotherPrincipalDisagreesOnlyThere()
    {
        var measured = Measure(Reading(1, "P1", "a", "b"), Reading(1, "P2", "a", "b") with { Principal = "b" });

        Assert.Equal((Full, Full, None), (measured.Total.Value, measured.Partial.Value, measured.Principal.Observed.Value));
    }

    [Fact]
    public void AnotherSetWithTheSamePrincipalAgreesThere()
    {
        var measured = Measure(Reading(1, "P1", "a", "b"), Reading(1, "P2", "a", "c"));

        Assert.Equal((None, Full), (measured.Total.Value, measured.Principal.Observed.Value));
    }

    [Fact]
    public void TieIsCountedApart()
    {
        var measured = Measure(Tied(1, "P1"), Tied(1, "P2"), Tied(2, "P1"), Reading(2, "P2", "a", "b"));

        Assert.Equal((2, 1, 1, 1), (measured.Total.Items, measured.Principal.Observed.Items, measured.Principal.Tied, measured.Principal.ChosenAgainstTied));
    }

    [Fact]
    public void PairOfChosenAgainstTiedStaysOutOfTheMeanOfItsItem()
    {
        var measured = Measure(Reading(1, "P1", "a", "b"), Reading(1, "P2", "a", "b"), Reading(1, "P3", "a", "b") with { Principal = "b" }, Tied(1, "P4"));

        var principal = measured.Principal;
        Assert.Equal((1, Fraction.Of(1, 3), 1, 0), (principal.Observed.Items, principal.Observed.Value, principal.Tied, principal.ChosenAgainstTied));
    }

    [Fact]
    public void SamePersonTwiceOnAnItemIsRefused()
    {
        var refused = Assert.Throws<ArgumentException>(() => Measure(Reading(1, "P1", "a"), Reading(1, "P1", "b")));

        Assert.Contains("two readings of the same person", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadingsThatDisagreeOnTheFirstOccurrenceAreRefused()
    {
        var refused = Assert.Throws<ArgumentException>(() => Measure(Reading(2, "P1", "a"), Reading(2, "P2", "a") with { FirstOccurrence = 1 }));

        Assert.Contains("more than one first occurrence", refused.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, "a")]
    [InlineData("a")]
    public void PrincipalWithoutADecisionOrADecisionWithoutItIsRefused(string? principal, params string[] categories)
    {
        var refused = Assert.Throws<ArgumentException>(() => Measure(new ItemReading(1, "P1", categories, principal, PrincipalDerived: false, FirstOccurrence: null)));

        Assert.Contains("exactly when it is decided", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void PrincipalOutsideItsCategoriesIsRefused()
    {
        var refused = Assert.Throws<ArgumentException>(() => Measure(Reading(1, "P1", "a", "b") with { Principal = "c" }));

        Assert.Contains("not among its categories", refused.Message, StringComparison.Ordinal);
    }

    private static CampaignAgreement Measure(params ItemReading[] readings) => ObservedAgreementMeasure.Of(readings, ReplicatedCounting.Once);

    private static ItemReading Reading(long item, string person, params string[] categories) =>
        new(item, person, categories, categories[0], PrincipalDerived: false, FirstOccurrence: null);

    private static ItemReading Tied(long item, string person) => Reading(item, person, "a", "b") with { PrincipalDerived = true };
}
