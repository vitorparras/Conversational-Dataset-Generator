using Core.Persistence.Content.Arbitrating;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>Where an item of a campaign stands, from what is recorded of it.</summary>
public sealed class CampaignItemStandingTests
{
    [Theory]
    [InlineData(false, null, false, true, CampaignItemState.AwaitingReading)]
    [InlineData(false, null, true, true, CampaignItemState.NoDivergence)]
    [InlineData(false, null, true, false, CampaignItemState.Undecidable)]
    [InlineData(true, null, true, true, CampaignItemState.InDivergence)]
    [InlineData(true, null, false, true, CampaignItemState.InDivergence)]
    [InlineData(true, true, true, true, CampaignItemState.Resolved)]
    [InlineData(true, false, true, true, CampaignItemState.Undecidable)]
    public void EachStandingIsDistinct(bool diverged, bool? chosen, bool read, bool decided, CampaignItemState expected) =>
        Assert.Equal(expected, CampaignItemStanding.StateOf(diverged, chosen, read, decided));
}
