namespace Core.Agreement.Tests;

/// <summary>What the measure says of each dimension (docs/requisitos/013-concordancia-comparavel.md).</summary>
public sealed class DimensionAgreementTests
{
    private static readonly MeasuredAxis Tone = new("tone", ["low", "high"]);
    private static readonly MeasuredAxis Threat = new("threat", ["yes", "no"]);

    [Fact]
    public void EachAxisHasItsOwnResult()
    {
        var measured = Measure([Tone, Threat], Valued(1, "P1", ("tone", "low"), ("threat", "yes")), Valued(1, "P2", ("tone", "low"), ("threat", "no")));

        var convention = new AgreementConvention(AgreementKind.Dimension, CreditFunction.Equality, ItemCredit.MeanOfPairs);
        Assert.Equal(
            [(Tone, convention, 1, Fraction.Of(1, 1)), (Threat, convention, 1, Fraction.Of(0, 1))],
            measured.Axes.Select(result => (result.Axis, result.Observed.Convention, result.Observed.Items, result.Observed.Value)));
    }

    [Fact]
    public void DomainWithoutAxesSaysSo()
    {
        var measured = Measure([], Valued(1, "P1"), Valued(1, "P2"));

        Assert.Equal((false, 0, 1), (measured.HasAxes, measured.Axes.Count, measured.Base.Items));
    }

    [Fact]
    public void DeclaredAxisNobodyFilledHasNoValue()
    {
        var measured = Measure([Tone], Valued(1, "P1"), Valued(1, "P2"));

        var result = Assert.Single(measured.Axes);
        Assert.Equal((true, 0, 1, null), (measured.HasAxes, result.Observed.Items, result.WithoutValue, result.Observed.Value));
    }

    [Fact]
    public void ItemWithoutValueStaysOut()
    {
        var measured = Measure(
            [Tone],
            Valued(1, "P1", ("tone", "low")),
            Valued(1, "P2", ("tone", "low")),
            Valued(2, "P1", ("tone", "low")),
            Valued(2, "P2", ("tone", "high")),
            Valued(2, "P3"));

        var result = Assert.Single(measured.Axes);
        Assert.Equal((1, 1, Fraction.Of(1, 1)), (result.Observed.Items, result.WithoutValue, result.Observed.Value));
    }

    [Theory]
    [InlineData("tone", "yes")]
    [InlineData("other", "low")]
    public void ValueTheDomainDidNotDeclareIsRefused(string axis, string value)
    {
        var refused = Assert.Throws<ArgumentException>(() => Measure([Tone, Threat], Valued(1, "P1", (axis, value))));

        Assert.Contains("no dimension of the domain admits", refused.Message, StringComparison.Ordinal);
    }

    private static DimensionsAgreement Measure(MeasuredAxis[] axes, params ItemReading[] readings) => DimensionMeasure.Of(readings, ReplicatedCounting.Once, axes);

    private static ItemReading Valued(long item, string person, params (string Axis, string Value)[] values) =>
        Readings.Of(item, person, "a") with { Dimensions = values.ToDictionary(given => given.Axis, given => given.Value) };
}
