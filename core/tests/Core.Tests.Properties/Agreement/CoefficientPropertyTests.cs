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

    private static List<Fraction?> Values(ItemReading[] rows)
    {
        var alpha = AlphaMeasure.Of(rows, ReplicatedCounting.Once);
        return [alpha.Uniform.Value, alpha.Overlap.Value, .. KappaMeasure.OfEachPair(rows, ReplicatedCounting.Once).Select(kappa => kappa.Value)];
    }

    private static Fraction? Lacking(ObservedAgreement observed) =>
        observed.Value is { } value ? Fraction.Of(value.Denominator - value.Numerator, value.Denominator) : null;
}
