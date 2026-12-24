using Core.Persistence.Content.Measuring;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>The readings of a campaign, before anything is measured of them.</summary>
public sealed class CampaignReadingsTests
{
    [Fact]
    public void EverythingCountsWhenTheCampaignDeclaresNothingElse() =>
        Assert.Equal(
            new CountedInDivergence(Categories: true, Principal: true, Axes: true),
            new CampaignReadings([], [], Suggestion: false, EveryReplicated: false).Counted);
}
