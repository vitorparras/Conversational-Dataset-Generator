namespace Core.Agreement.Tests;

/// <summary>What the coefficient of the campaign says of any number of readings per item (docs/pesquisa/003-metricas-de-concordancia.md).</summary>
public sealed class AlphaTests
{
    [Fact]
    public void MissingReadingIsNoDisagreement()
    {
        var alpha = Measure(
            Readings.Of(1, "P1", "a"),
            Readings.Of(1, "P2", "a"),
            Readings.Of(1, "P3", "a"),
            Readings.Of(2, "P1", "b"),
            Readings.Of(2, "P2", "b"),
            Readings.Of(3, "P3", "c"));

        Assert.Equal((Fraction.Of(0, 1), Fraction.Of(1, 1)), (alpha.Uniform.ObservedDisagreement, alpha.Uniform.Value));
        Assert.Equal((5, 2, 1), (alpha.Readings, alpha.Base.Items, alpha.Base.SingleReading));
    }

    [Fact]
    public void ItemsByNumberOfReadingsAreTold()
    {
        var alpha = Measure(
            Readings.Of(1, "P1", "a"),
            Readings.Of(1, "P2", "a"),
            Readings.Of(1, "P3", "a"),
            Readings.Of(2, "P1", "b"),
            Readings.Of(2, "P2", "b"),
            Readings.Of(3, "P1", "b"),
            Readings.Of(3, "P3", "b"),
            Readings.Of(4, "P1", "b"));

        Assert.Equal([new ItemsOfReadings(2, 2), new ItemsOfReadings(3, 1)], alpha.Items);
        Assert.Equal(7, alpha.Readings);
    }

    [Fact]
    public void DistanceTravelsWithTheResult()
    {
        var alpha = Measure(Readings.Of(1, "P1", "a"), Readings.Of(1, "P2", "a", "b"), Readings.Of(2, "P1", "c"), Readings.Of(2, "P2", "c"));

        Assert.Equal(
            [
                (new AgreementConvention(AgreementKind.SetTotal, CreditFunction.Equality, ItemCredit.MeanOfPairsPerReading), Fraction.Of(2, 5)),
                (new AgreementConvention(AgreementKind.SetPartial, CreditFunction.Jaccard, ItemCredit.MeanOfPairsPerReading), Fraction.Of(2, 3)),
            ],
            new[] { alpha.Uniform, alpha.Overlap }.Select(coefficient => (coefficient.Convention, coefficient.Value)));
    }

    [Fact]
    public void OneSetAloneLeavesNoValue()
    {
        var alpha = Measure(Readings.Of(1, "P1", "a", "b"), Readings.Of(1, "P2", "b", "a"));

        Assert.Equal((Fraction.Of(0, 1), Fraction.Of(0, 1), null), (alpha.Uniform.ObservedDisagreement, alpha.Uniform.ChanceDisagreement, alpha.Uniform.Value));
    }

    private static CampaignAlpha Measure(params ItemReading[] readings) => AlphaMeasure.Of(readings, ReplicatedCounting.Once);
}
