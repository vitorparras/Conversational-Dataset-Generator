using Core.Ingestion.Contracts.Measuring;
using Core.Persistence.Content.Opinions;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>What the progress told of the campaign is kept with the counts it published, and goes with the measurement made after it.</summary>
[Trait("Category", "Database")]
public sealed class CampaignToldTests
{
    private const string Told = "SELECT coalesce(told::text, '') FROM content.published_count WHERE campaign_id IS NOT NULL";
    private const CampaignNumbers Everything = CampaignNumbers.Decided | CampaignNumbers.Waiting | CampaignNumbers.Twice | CampaignNumbers.Items | CampaignNumbers.Rest;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task PublicationKeepsWhatItToldAndTheOneBefore()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        _ = await ready.OpenAsync();
        var counts = new ProgressCounts(ready.World.Content.DataSource);
        _ = await counts.ReadAsync(ready.Evaluator, 1, null, 1, Token);
        var first = await ToldAsync(ready);
        await ready.AgreeAsync(0, 1);

        _ = await counts.ReadAsync(ready.Evaluator, 1, null, 1, Token);

        // Four items, none read, then two read by both: with the limit of one nothing hides.
        Assert.Equal("{0,0,0,4,31,0,0,0}", first);
        Assert.Equal("{2,0,2,4,31,0,0,0,0,0,0,4,31,0,0,0}", await ToldAsync(ready));
    }

    [DatabaseFact]
    public async Task PublicationOfBeforeSaysWhatItTellsWithoutMovingItsDate()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        _ = await ready.OpenAsync();
        var counts = new ProgressCounts(ready.World.Content.DataSource);
        var first = await counts.ReadAsync(ready.Evaluator, 1, null, 1, Token);
        _ = await ready.World.Content.AsSuperuserAsync("UPDATE content.published_count SET told = NULL WHERE campaign_id IS NOT NULL");
        Assert.Empty(await ToldAsync(ready));

        var second = await counts.ReadAsync(ready.Evaluator, 1, null, 1, Token);

        Assert.Equal("{0,0,0,4,31,0,0,0}", await ToldAsync(ready));
        Assert.Equal(first.Campaign, second.Campaign);
    }

    [DatabaseFact]
    public async Task MeasurementKeepsWhereTheCampaignWasAndWhatTheProgressTold()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = await ready.OpenAsync();
        await ready.AgreeAsync(0, 1);
        _ = await new ProgressCounts(ready.World.Content.DataSource).ReadAsync(ready.Evaluator, 1, null, 1, Token);
        _ = await ready.ReadAsync(2, ready.World.First);
        _ = await ready.ReadAsync(2, ready.World.Second, MeasurementCase.CategoryB);

        _ = await ready.MeasureAsync(campaign.Id);

        var beside = Assert.Single(await ready.KeptAsync(campaign.Id)).Beside!;
        Assert.Equal((1, new ToldCampaign(2, 0, 3, 4)), (beside.Diverged, beside.At));
        Assert.Equal([new ToldCampaign(2, 0, 2, 4, Everything)], beside.Others);
    }

    // The opinion publishes the progress and goes last; a measurement made after it keeps what the two told.
    [DatabaseFact]
    public async Task MeasurementKeepsWhatTheOpinionBeforeItTold()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = await ready.OpenAsync();
        await ready.AgreeAsync(0, 1);
        Assert.Equal(OpinionOutcome.Done, await ready.IssueAsync(campaign.Id));

        _ = await ready.MeasureAsync(campaign.Id);

        var others = Assert.Single(await ready.KeptAsync(campaign.Id)).Beside!.Others;
        Assert.Equal([new ToldCampaign(2, 0, 2, 4)], others.Select(one => one with { Told = CampaignNumbers.None }).Distinct());
        Assert.Equal(2, others.Count);
        Assert.True(others[^1].Told.HasFlag(CampaignNumbers.Open));
    }

    private static async Task<string> ToldAsync(MeasurementCase ready) => Assert.Single(await CampaignProgressTests.PublishedAsync(ready.World.Content.Database, Told));
}
