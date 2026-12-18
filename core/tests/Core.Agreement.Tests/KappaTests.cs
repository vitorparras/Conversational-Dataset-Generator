namespace Core.Agreement.Tests;

/// <summary>What the coefficient of two people says, and what it says along with it (docs/pesquisa/003-metricas-de-concordancia.md).</summary>
public sealed class KappaTests
{
    [Fact]
    public void KappaComesWithWhatItHides()
    {
        var kappa = Between(Readings.Of(1, "P1", "a"), Readings.Of(1, "P2", "b"), Readings.Of(2, "P1", "a"), Readings.Of(2, "P2", "a"));

        Assert.Equal(
            (Fraction.Of(0, 1), Fraction.Of(1, 2), Fraction.Of(1, 2), 2, Fraction.Of(3, 4), "P1", "P2"),
            (kappa.Value, kappa.Chance, kappa.Observed.Value, kappa.Observed.Items, kappa.Concentration, kappa.First.Person, kappa.Second.Person));
        Assert.Equal([new CategoryUse("a", 2)], kappa.First.Categories);
        Assert.Equal([new CategoryUse("a", 1), new CategoryUse("b", 1)], kappa.Second.Categories);
    }

    [Fact]
    public void ConventionAndBaseOfTheCampaignTravelWithTheResult()
    {
        var kappa = Between(Readings.Of(1, "P1", "a"), Readings.Of(1, "P2", "a"), Readings.Of(2, "P1", "a"));

        Assert.Equal(
            (new AgreementConvention(AgreementKind.Principal, CreditFunction.Equality, ItemCredit.MeanOfPairs),
                new AgreementBase(ReplicatedCounting.Once, Items: 1, SingleReading: 1, Undecided: 0, Replicated: 0, WholeMaterial: 0)),
            (kappa.Observed.Convention, kappa.Base));
    }

    [Theory]
    [InlineData("P1", "P2", "P3")]
    [InlineData("P1")]
    [InlineData("P1", "P1")]
    public void MoreThanTwoPeopleIsRefusedWithTheReason(params string[] people)
    {
        ItemReading[] readings = [Readings.Of(1, "P1", "a"), Readings.Of(1, "P2", "a"), Readings.Of(1, "P3", "a")];

        var outcome = KappaMeasure.Of(readings, ReplicatedCounting.Once, new KappaRequest(AgreementKind.Principal, people));

        Assert.Equal(new KappaOutcome(null, KappaRefusal.NotTwoPeople), outcome);
    }

    [Theory]
    [InlineData(AgreementKind.SetTotal)]
    [InlineData(AgreementKind.SetPartial)]
    [InlineData(AgreementKind.Dimension)]
    [InlineData(AgreementKind.Boundary)]
    public void WhatIsNotThePrincipalIsRefusedWithTheReason(AgreementKind kind)
    {
        ItemReading[] readings = [Readings.Of(1, "P1", "a"), Readings.Of(1, "P2", "a")];

        var outcome = KappaMeasure.Of(readings, ReplicatedCounting.Once, new KappaRequest(kind, ["P1", "P2"]));

        Assert.Equal(new KappaOutcome(null, KappaRefusal.NotThePrincipal), outcome);
    }

    [Fact]
    public void DominantCategoryGivesALowCoefficient()
    {
        var together = Enumerable.Range(1, 8).SelectMany(item => new[] { Readings.Of(item, "P1", "a"), Readings.Of(item, "P2", "a") });

        var kappa = Between([.. together, Readings.Of(9, "P1", "a"), Readings.Of(9, "P2", "b"), Readings.Of(10, "P1", "b"), Readings.Of(10, "P2", "a")]);

        Assert.Equal((Fraction.Of(4, 5), Fraction.Of(-1, 9), Fraction.Of(9, 10)), (kappa.Observed.Value, kappa.Value, kappa.Concentration));
    }

    [Fact]
    public void NegativeCoefficientIsExplained()
    {
        var kappa = Between(Readings.Of(1, "P1", "a"), Readings.Of(1, "P2", "b"), Readings.Of(2, "P1", "b"), Readings.Of(2, "P2", "a"));

        Assert.Equal((Fraction.Of(-1, 1), KappaCaution.InstructionOrLabelsAtFault), (kappa.Value, kappa.Caution));
    }

    [Fact]
    public void CoefficientOfZeroCarriesNoCaution()
    {
        var kappa = Between(Readings.Of(1, "P1", "a"), Readings.Of(1, "P2", "b"));

        Assert.Equal((Fraction.Of(0, 1), null), (kappa.Value, kappa.Caution));
    }

    [Fact]
    public void PositiveCoefficientCarriesNoCaution()
    {
        var kappa = Between(Readings.Of(1, "P1", "a"), Readings.Of(1, "P2", "a"), Readings.Of(2, "P1", "b"), Readings.Of(2, "P2", "b"));

        Assert.Equal((Fraction.Of(1, 1), null), (kappa.Value, kappa.Caution));
    }

    [Fact]
    public void ChanceThatExplainsEverythingLeavesNoValue()
    {
        var kappa = Between(Readings.Of(1, "P1", "a"), Readings.Of(1, "P2", "a"));

        Assert.Equal((Fraction.Of(1, 1), Fraction.Of(1, 1), null), (kappa.Observed.Value, kappa.Chance, kappa.Value));
    }

    [Fact]
    public void ItemOfChosenAgainstTiedStaysOutAndIsCounted()
    {
        var kappa = Between(Readings.Of(1, "P1", "a"), Readings.Of(1, "P2", "a") with { PrincipalDerived = true });

        Assert.Equal((0, 1, null, null, null), (kappa.Observed.Items, kappa.ChosenAgainstTied, kappa.Chance, kappa.Concentration, kappa.Value));
    }

    [Fact]
    public void EachPairOfPeopleThatReadAnItemTogetherHasItsOwn()
    {
        ItemReading[] readings = [Readings.Of(1, "P2", "a"), Readings.Of(1, "P1", "a"), Readings.Of(2, "P3", "a"), Readings.Of(2, "P2", "b")];

        var pairs = KappaMeasure.OfEachPair(readings, ReplicatedCounting.Once);

        Assert.Equal([("P1", "P2", 1), ("P2", "P3", 1)], pairs.Select(kappa => (kappa.First.Person, kappa.Second.Person, kappa.Observed.Items)));
    }

    [Fact]
    public void PairWithOnlyChosenAgainstTiedIsStillTold()
    {
        ItemReading[] readings = [Readings.Of(1, "P1", "a"), Readings.Of(1, "P2", "a") with { PrincipalDerived = true }];

        var kappa = Assert.Single(KappaMeasure.OfEachPair(readings, ReplicatedCounting.Once));

        Assert.Equal((0, 1), (kappa.Observed.Items, kappa.ChosenAgainstTied));
    }

    /// <summary>Asked with the people out of order, which changes nothing.</summary>
    private static PairKappa Between(params ItemReading[] readings) =>
        KappaMeasure.Of(readings, ReplicatedCounting.Once, new KappaRequest(AgreementKind.Principal, ["P2", "P1"])).Kappa!;
}
