using System.Numerics;
using Core.Agreement;
using Core.Tests.Support.Harness;
using CsCheck;

namespace Core.Tests.Properties.Agreement;

/// <summary>What holds for the observed agreement of any readings (docs/requisitos/016-metricas-recalculaveis.md).</summary>
public sealed class ObservedAgreementPropertyTests
{
    [Theory]
    [InlineData(ReplicatedCounting.Once)]
    [InlineData(ReplicatedCounting.Every)]
    [Trait("Kind", "Property")]
    public void OrderOfTheRowsChangesNothing(ReplicatedCounting counting) =>
        PropertyRunner.FromProcess().Check(
            SyntheticCampaigns.Orders, order => Assert.Equal(ObservedAgreementMeasure.Of(order.Rows, counting), ObservedAgreementMeasure.Of(order.Shuffled, counting)));

    [Theory]
    [InlineData(ReplicatedCounting.Once)]
    [InlineData(ReplicatedCounting.Every)]
    [Trait("Kind", "Property")]
    public void AgreementStaysBetweenZeroAndOne(ReplicatedCounting counting) =>
        PropertyRunner.FromProcess().Check(SyntheticCampaigns.Rows, rows =>
        {
            var measured = ObservedAgreementMeasure.Of(rows, counting);

            Assert.All(
                new[] { measured.Total, measured.Partial, measured.Principal.Observed }.Select(observed => observed.Value).OfType<Fraction>(),
                value => Assert.InRange(value.Numerator, BigInteger.Zero, value.Denominator));
        });
}
