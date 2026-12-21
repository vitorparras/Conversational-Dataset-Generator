using Core.Persistence.Content.Measuring;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>Each point that differs between two measurements is named, one by one, and what does not change the number prevents nothing.</summary>
public sealed class MeasurementComparisonTests
{
    private static readonly MeasurementBase Base = new()
    {
        DomainId = 1,
        CampaignId = 1,
        TaxonomyVersion = "ensaio-1",
        Unit = "comment",
        EveryReplicated = false,
        Credit = "jaccard",
        Distance = "nominal",
        Suggestion = false,
        DecimalPlaces = 6,
    };

    [Fact]
    public void EachPointThatDiffersIsNamed()
    {
        (MeasurementBase Other, MeasurementPoint Point)[] others =
        [
            (Base with { TaxonomyVersion = "ensaio-2" }, MeasurementPoint.Taxonomy), (Base with { Unit = "document" }, MeasurementPoint.Unit),
            (Base with { EveryReplicated = true }, MeasurementPoint.Replicated), (Base with { Credit = "zqx" }, MeasurementPoint.Credit),
            (Base with { Distance = "zqx" }, MeasurementPoint.Distance), (Base with { Suggestion = true }, MeasurementPoint.Suggestion),
            (Base with { DecimalPlaces = 5 }, MeasurementPoint.Rounding),
        ];

        Assert.Equal(Enum.GetValues<MeasurementPoint>(), others.Select(other => other.Point));
        Assert.All(others, other => Assert.Equal([other.Point], MeasurementComparison.PreventedBy(Base, other.Other)));
    }

    [Fact]
    public void AnotherCampaignOfAnotherDomainIsStillCompared()
    {
        Assert.Empty(MeasurementComparison.PreventedBy(Base, Base with { CampaignId = 2 }));
        Assert.Empty(MeasurementComparison.PreventedBy(Base, Base with { DomainId = 2, TaxonomyVersion = "ensaio-2" }));
    }
}
