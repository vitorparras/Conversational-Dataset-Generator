using Core.Persistence.Content;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>
/// The campaign in the progress follows the rule of the batches (0088): its first reading publishes its counts, and a change of a part by less than the limit gives the counts of before
/// and their date.
/// </summary>
[Trait("Category", "Database")]
public sealed class CampaignProgressTests
{
    private const int Limit = 5;
    private const string PublishedParts = "SELECT parts::text FROM content.published_count WHERE campaign_id IS NOT NULL";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task CampaignFollowsTheSameRule()
    {
        await using var ready = await CampaignCase.CreateAsync();
        var opened = await ready.OpenedAsync();
        var reader = await ready.World.Content.PersonAsync("zqx-active");
        var counts = new ProgressCounts(ready.World.Content.DataSource);
        var first = await counts.ReadAsync(reader, 1, null, Limit, Token);
        Assert.Equal(AnnotationOutcome.Recorded, await CampaignCase.AnnotateAsync(ready.World, ready.Comments[0], ready.World.First));

        var second = await counts.ReadAsync(reader, 1, null, Limit, Token);

        // Two comments, none read yet: nothing decided, nothing waiting, none read twice; one reading after moves one item to waiting, less than the limit.
        Assert.Equal(new ProgressCampaign(opened.Number, true, 100, 0, 0, 0, 2), first.Campaign);
        Assert.Equal(first.Campaign, second.Campaign);
        Assert.Equal(first.PublishedAt, second.PublishedAt);
        Assert.Equal(["{0,0,2,0,2}"], await ready.World.Content.Database.FirstColumnAsOwnerAsync(PublishedParts));
    }
}
