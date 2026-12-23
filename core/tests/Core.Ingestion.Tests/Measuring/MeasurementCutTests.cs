using Core.Ingestion.Contracts.Measuring;

namespace Core.Ingestion.Tests.Measuring;

/// <summary>When the agreement tells no count at all, with the limit of five, in a campaign whose every item is of two people.</summary>
public sealed class MeasurementCutTests
{
    private static readonly SmallGroups Groups = new(everyoneTwice: true, 5);

    // Of the 60 read twice, 57 measured leave the 3 somebody did not decide, whatever else hides.
    [Fact]
    public void NothingIsToldWhenTheMeasuredGiveAGroupBackByThemselves()
    {
        var now = new ToldCampaign(60, 0, 60, 60, CampaignNumbers.Twice);

        Assert.Null(MeasurementCut.Of(new CampaignScreen(now, new MeasuredCounts(57, 20, 0, null, null, EveryReplicated: true)), [new CampaignScreen(now)], Groups));
    }

    [Fact]
    public void CountsNotGivenAreRefused()
    {
        var progress = new CampaignScreen(new ToldCampaign(60, 0, 60, 60));
        var measurement = progress with { Measured = new MeasuredCounts(60, 20, 0, 0, 0, EveryReplicated: true) };

        Assert.Throws<ArgumentNullException>("measurement", () => MeasurementCut.Of(null!, [], Groups));
        Assert.Throws<ArgumentNullException>("measurement.Measured", () => MeasurementCut.Of(progress, [], Groups));
        Assert.Throws<ArgumentNullException>("others", () => MeasurementCut.Of(measurement, null!, Groups));
        Assert.Throws<ArgumentNullException>("groups", () => MeasurementCut.Of(measurement, [], null!));
    }
}
