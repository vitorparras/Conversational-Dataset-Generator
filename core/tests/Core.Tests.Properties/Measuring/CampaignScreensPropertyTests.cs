using Core.Tests.Support.Harness;

namespace Core.Tests.Properties.Measuring;

/// <summary>What holds between the screens that tell the counts of a campaign: no sum or difference of the numbers of the progress and of the agreement gives back how many items a small group has.</summary>
public sealed class CampaignScreensPropertyTests
{
    [Theory]
    [Trait("Kind", "Property")]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(10)]
    public void NoSumOrDifferenceOfTheScreensGivesASmallGroupBack(int limit) =>
        PropertyRunner.FromProcess().Check(DrawnCampaign.Drawn, campaign =>
        {
            string[] givenBack = [.. new WatchedCampaign(campaign, limit).Visits().SelectMany(numbers => ScreensAttack.Of(numbers, campaign.EveryoneTwice, limit))];

            Assert.True(givenBack is [], string.Join('\n', givenBack));
        });
}
