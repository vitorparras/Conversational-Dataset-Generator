namespace Core.Agreement.Tests;

/// <summary>What the measure says of the limits of two spans (docs/requisitos/009-anotacao-de-trecho-estavel.md).</summary>
public sealed class BoundaryAgreementTests
{
    private const int Tolerance = 2;

    [Theory]
    [InlineData(10, 20)]
    [InlineData(8, 20)]
    [InlineData(12, 20)]
    [InlineData(10, 18)]
    [InlineData(10, 22)]
    [InlineData(12, 22)]
    public void LimitsWithinTheToleranceAgree(int start, int end)
    {
        var measured = Measure(Marked(1, "P1", 10, 20), Marked(1, "P2", start, end));

        Assert.Equal(Fraction.Of(1, 1), measured.Observed.Value);
    }

    [Theory]
    [InlineData(7, 20)]
    [InlineData(13, 20)]
    [InlineData(10, 17)]
    [InlineData(10, 23)]
    public void BeyondItIsABoundaryDisagreement(int start, int end)
    {
        ItemReading[] readings = [Marked(1, "P1", 10, 20), Marked(1, "P2", start, end)];

        var (boundary, categories) = (Measure(readings), ObservedAgreementMeasure.Of(readings, ReplicatedCounting.Once));

        Assert.Equal((Fraction.Of(0, 1), Fraction.Of(1, 1)), (boundary.Observed.Value, categories.Total.Value));
    }

    [Fact]
    public void AnotherCategoryOnTheSameSpanIsNoBoundaryDisagreement()
    {
        ItemReading[] readings = [Marked(1, "P1", 10, 20), Marked(1, "P2", 10, 20) with { Categories = ["b"], Principal = "b" }];

        var (boundary, categories) = (Measure(readings), ObservedAgreementMeasure.Of(readings, ReplicatedCounting.Once));

        Assert.Equal((Fraction.Of(1, 1), Fraction.Of(0, 1)), (boundary.Observed.Value, categories.Total.Value));
    }

    [Fact]
    public void ToleranceComesOutWithTheNumber()
    {
        var measured = Measure(Marked(1, "P1", 10, 20), Marked(1, "P2", 10, 20));

        Assert.Equal(
            (Tolerance, new AgreementConvention(AgreementKind.Boundary, CreditFunction.WithinTolerance, ItemCredit.MeanOfPairs), 1),
            (measured.Tolerance, measured.Observed.Convention, measured.Observed.Items));
    }

    [Fact]
    public void StaleSpanStaysOut()
    {
        var measured = Measure(Marked(1, "P1", 10, 20), Stale(1, "P2", 10, 20));

        Assert.Equal((1, 0, 1, null), (measured.Base.Items, measured.Observed.Items, measured.Stale, measured.Observed.Value));
    }

    [Fact]
    public void StaleSpanLeavesTheOthersOfItsItemCompared()
    {
        var measured = Measure(Marked(1, "P1", 10, 20), Stale(1, "P2", 50, 60), Marked(1, "P3", 10, 20));

        Assert.Equal((1, 1, Fraction.Of(1, 1)), (measured.Observed.Items, measured.Stale, measured.Observed.Value));
    }

    [Fact]
    public void StaleSpanOfAnItemOutOfTheBaseIsNotCounted()
    {
        var measured = Measure(Stale(1, "P1", 10, 20));

        Assert.Equal((0, 1, 0), (measured.Base.Items, measured.Base.SingleReading, measured.Stale));
    }

    [Theory]
    [InlineData(20, 1)]
    [InlineData(21, 0)]
    public void ToleranceOfZeroAsksForTheSameLimits(int end, int credit)
    {
        var measured = BoundaryMeasure.Of([Marked(1, "P1", 10, 20), Marked(1, "P2", 10, end)], ReplicatedCounting.Once, tolerance: 0);

        Assert.Equal((0, Fraction.Of(credit, 1)), (measured.Tolerance, measured.Observed.Value));
    }

    [Theory]
    [InlineData(-1, 5)]
    [InlineData(5, 5)]
    [InlineData(6, 5)]
    public void SpanThatHoldsNothingIsRefused(int start, int end) => Assert.Throws<ArgumentException>(() => Measure(Marked(1, "P1", start, end)));

    [Fact]
    public void DecisionWithoutASpanIsRefused() => Assert.Throws<ArgumentException>(() => Measure(Readings.Of(1, "P1", "a")));

    [Fact]
    public void OneDecisionWithoutASpanIsEnoughToRefuse()
    {
        var refused = Assert.Throws<ArgumentException>(() => Measure(Marked(1, "P1", 10, 20), Readings.Of(1, "P2", "a")));

        Assert.Contains("no span that holds text", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void OnlyTheDecisionOnAnItemNeedsASpan()
    {
        var undecided = Readings.Of(1, "P2", "a") with { Categories = [], Principal = null };

        var measured = Measure(Marked(1, "P1", 10, 20), undecided, Readings.Of(1, "P1", "a") with { Item = null });

        Assert.Equal((0, 1, 1), (measured.Base.Items, measured.Base.Undecided, measured.Base.WholeMaterial));
    }

    [Fact]
    public void NegativeToleranceIsRefused() => Assert.Throws<ArgumentOutOfRangeException>(() => BoundaryMeasure.Of([], ReplicatedCounting.Once, -1));

    private static BoundaryAgreement Measure(params ItemReading[] readings) => BoundaryMeasure.Of(readings, ReplicatedCounting.Once, Tolerance);

    private static ItemReading Marked(long item, string person, int start, int end) => Readings.Of(item, person, "a") with { Span = new ReadingSpan(start, end, Stale: false) };

    private static ItemReading Stale(long item, string person, int start, int end) => Marked(item, person, start, end) with { Span = new ReadingSpan(start, end, Stale: true) };
}
