using Core.Agreement;
using Core.Tests.Support.Harness;
using CsCheck;

namespace Core.Tests.Properties.Agreement;

/// <summary>What holds for the coefficients of any readings (docs/requisitos/016-metricas-recalculaveis.md).</summary>
public sealed class CoefficientPropertyTests
{
    [Fact]
    [Trait("Kind", "Property")]
    public void OrderOfTheRowsChangesNoCoefficient() =>
        PropertyRunner.FromProcess().Check(SyntheticCampaigns.Orders, order => Assert.Equal(Values(order.Rows), Values(order.Shuffled)));

    [Fact]
    [Trait("Kind", "Property")]
    public void NoCoefficientPassesOne() =>
        PropertyRunner.FromProcess().Check(
            SyntheticCampaigns.Rows, rows => Assert.All(Values(rows).OfType<Fraction>(), value => Assert.True(value.Numerator <= value.Denominator)));

    [Fact]
    [Trait("Kind", "Property")]
    public void WithTwoReadingsPerItemTheAlphaObservesWhatTheAgreementLacks() =>
        PropertyRunner.FromProcess().Check(SyntheticCampaigns.Rows, rows =>
        {
            ItemReading[] pair = [.. rows.Where(reading => reading.Person != "P3")];
            var (observed, alpha) = (ObservedAgreementMeasure.Of(pair, ReplicatedCounting.Once), AlphaMeasure.Of(pair, ReplicatedCounting.Once));

            Assert.Equal((Lacking(observed.Total), Lacking(observed.Partial)), (alpha.Uniform.ObservedDisagreement, alpha.Overlap.ObservedDisagreement));
        });

    [Fact]
    [Trait("Kind", "Property")]
    public void OrderOfTheRowsChangesNoDimension() =>
        PropertyRunner.FromProcess().Check(SyntheticCampaigns.ValuedOrders, order => Assert.Equal(Along(order.Rows), Along(order.Shuffled)));

    [Fact]
    [Trait("Kind", "Property")]
    public void WiderToleranceNeverLowersTheAgreementOnTheBoundary() =>
        PropertyRunner.FromProcess().Check(Gen.Select(SyntheticCampaigns.Marked, Gen.Int[0, 6], Gen.Int[1, 6]), marked =>
        {
            var (rows, tolerance, wider) = marked;

            var (strict, loose) = (Boundary(rows, tolerance), Boundary(rows, tolerance + wider));

            Assert.Equal(strict.Items, loose.Items);
            Assert.True(loose.Credit.Minus(strict.Credit).Numerator.Sign >= 0);
        });

    private static IReadOnlyList<DimensionAgreement> Along(ItemReading[] rows) => DimensionMeasure.Of(rows, ReplicatedCounting.Once, SyntheticCampaigns.Axes).Axes;

    private static ObservedAgreement Boundary(ItemReading[] rows, int tolerance) => BoundaryMeasure.Of(rows, ReplicatedCounting.Once, tolerance).Observed;

    private static List<Fraction?> Values(ItemReading[] rows)
    {
        var alpha = AlphaMeasure.Of(rows, ReplicatedCounting.Once);
        return [alpha.Uniform.Value, alpha.Overlap.Value, .. KappaMeasure.OfEachPair(rows, ReplicatedCounting.Once).Select(kappa => kappa.Value)];
    }

    private static Fraction? Lacking(ObservedAgreement observed) =>
        observed.Value is { } value ? Fraction.Of(value.Denominator - value.Numerator, value.Denominator) : null;
}
