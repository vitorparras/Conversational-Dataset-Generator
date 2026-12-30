using Core.Ingestion.Contracts.Measuring;
using Core.Persistence.Content;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Content.Opinions;
using Core.Persistence.Custody.Verification;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Ingestion;

/// <summary>
/// The counts the progress gives of the campaign are the ones last published (0088), counted whole for whoever reads: the first reading publishes, a change of a part by less than the limit
/// keeps the published ones and one of the limit publishes anew. What was kept of a batch up to decision 0106 is not read, and a chain already broken publishes nothing.
/// </summary>
[Trait("Category", "Database")]
public sealed class ProgressPublicationTests
{
    private const int Limit = 5;
    private const string PublishedOfTheBatches = "SELECT string_agg(parts::text, ' ') FROM content.published_count WHERE batch_id IS NOT NULL";
    private const string KeepOfTheBatch = "INSERT INTO content.published_count (domain_id, batch_id, parts) VALUES (@domain, @batch, '{41,42,43}')";
    private const string PublishedOfTheCampaign = "SELECT parts::text FROM content.published_count WHERE campaign_id IS NOT NULL";
    private const string ToldOfTheCampaign = "SELECT coalesce(told::text, '') FROM content.published_count WHERE campaign_id IS NOT NULL";

    private const string ChangeTheFirstEvent =
        "ALTER TABLE public.custody_event DISABLE TRIGGER custody_event_never_changed; UPDATE public.custody_event SET item_id = item_id + 1 WHERE sequence = 1; "
        + "ALTER TABLE public.custody_event ENABLE ALWAYS TRIGGER custody_event_never_changed";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task CountsKeptOfABatchAreNeitherReadNorReplaced()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await AcceptedBatchAsync(world, 2);
        await SeededAssignments.EveryoneAsync(world.Database, IngestionWorld.Domain);
        var reader = await world.PersonAsync("zqx-active");
        _ = await world.AsSuperuserAsync(KeepOfTheBatch, ("domain", IngestionWorld.Domain), ("batch", batch));
        Assert.Equal("{41,42,43}", await world.AsSuperuserAsync(PublishedOfTheBatches));

        var read = await new ProgressCounts(world.DataSource).ReadAsync(reader, IngestionWorld.Domain, Limit, Token);

        // Up to decision 0106 each batch published its items by condition: what is kept of that no reading brings.
        Assert.Equal((ProgressOutcome.Read, 1, true, new ToldCampaign(0, 0, 0, 2)), StateOf(read));
        Assert.Equal([KeyValuePair.Create(BatchState.Accepted, 1L)], read.Batches);
        Assert.Equal("{41,42,43}", await world.AsSuperuserAsync(PublishedOfTheBatches));
        Assert.Equal("{0,0,2,0,2,2}", await world.AsSuperuserAsync(PublishedOfTheCampaign));
    }

    [DatabaseFact]
    public async Task CampaignCountsTheReadingOfAnotherAndIsPublishedOnce()
    {
        await using var world = await IngestionWorld.CreateAsync();
        _ = await AcceptedBatchAsync(world, 2);
        await SeededAssignments.EveryoneAsync(world.Database, IngestionWorld.Domain);
        var item = (long)(await world.AsSuperuserAsync("SELECT min(id) FROM content.item_text"))!;
        _ = await SeededAnnotations.RecordAsync(world.DataSource, IngestionWorld.Domain, await world.PersonAsync("zqx-active"), item);
        var reader = await world.PersonAsync("zqx-curator");
        var counts = new ProgressCounts(world.DataSource);

        var first = await counts.ReadAsync(reader, IngestionWorld.Domain, Limit, Token);
        var second = await counts.ReadAsync(reader, IngestionWorld.Domain, Limit, Token);

        // Of the two items the one who annotates read one, which nobody else is to read: one decided, none waiting, none read twice, and one left.
        Assert.Equal((ProgressOutcome.Read, 1, true, new ToldCampaign(1, 0, 0, 2)), StateOf(first));
        Assert.Equal("{1,0,1,0,2,2}", await world.AsSuperuserAsync(PublishedOfTheCampaign));
        Assert.Equal(first.Campaign, second.Campaign);
    }

    [DatabaseFact]
    public async Task CampaignChangedByTheLimitPublishesAnewAndTheClosedOneIsStillTold()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await AcceptedBatchAsync(world, 6);
        await SeededAssignments.EveryoneAsync(world.Database, IngestionWorld.Domain);
        var reader = await world.PersonAsync("zqx-active");
        var counts = new ProgressCounts(world.DataSource);
        var first = await counts.ReadAsync(reader, IngestionWorld.Domain, Limit, Token);
        var told = (string)(await world.AsSuperuserAsync(ToldOfTheCampaign))!;
        await EmptyItemsAsync(world, batch, Limit);
        await SeededCampaigns.CloseAsync(world.Database.AppConnectionString, IngestionWorld.Domain);

        var second = await counts.ReadAsync(reader, IngestionWorld.Domain, Limit, Token);

        Assert.Equal((ProgressOutcome.Read, 1, true, new ToldCampaign(0, 0, 0, 6)), StateOf(first));
        Assert.Equal((ProgressOutcome.Read, 1, false, new ToldCampaign(0, 0, 0, 1)), StateOf(second));
        Assert.True(second.Campaign!.PublishedAt > first.Campaign!.PublishedAt);
        Assert.Equal("{0,0,1,0,1,1}", await world.AsSuperuserAsync(PublishedOfTheCampaign));
        // What the publication before told goes after what the new one tells.
        Assert.EndsWith("," + told.TrimStart('{'), (string)(await world.AsSuperuserAsync(ToldOfTheCampaign))!, StringComparison.Ordinal);
    }

    // Three items, one emptied, then another: with the limit of one each reading tells its total, and what the last says does not come from the two readings kept alone. A limit raised
    // after it was told hides the total and leaves the notice.
    [DatabaseFact]
    public async Task TotalThatFellIsSaidFromThatReadingOn()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await AcceptedBatchAsync(world, 3);
        await SeededAssignments.EveryoneAsync(world.Database, IngestionWorld.Domain);
        var reader = await world.PersonAsync("zqx-active");
        var counts = new ProgressCounts(world.DataSource);
        List<(long Items, long Highest, bool Says)> read = [];

        _ = await ReadAsync();
        await EmptyItemsAsync(world, batch, 1);
        _ = await ReadAsync();
        Assert.False((await ReadAsync(limit: 5)).HasFlag(CampaignNumbers.Items));
        var left = (long)(await world.AsSuperuserAsync("SELECT max(id) FROM content.item_text"))!;
        _ = await SeededAnnotations.RecordAsync(world.DataSource, IngestionWorld.Domain, reader, left);
        _ = await ReadAsync();
        _ = await ReadAsync();

        Assert.Equal([(3, 0, false), (2, 3, true), (2, 3, true), (2, 3, true), (2, 3, true)], read);

        async Task<CampaignNumbers> ReadAsync(int limit = 1)
        {
            var told = (await counts.ReadAsync(reader, IngestionWorld.Domain, limit, Token)).Campaign!.Counts;
            read.Add((told.Items, told.Highest, told.SaysFell));
            return told.Told;
        }
    }

    [DatabaseTheory]
    [InlineData("SELECT 1")]
    [InlineData("UPDATE content.published_count SET told = NULL WHERE campaign_id IS NOT NULL")]
    public async Task ReadingThatMayNotPublishKeepsTheCountsAndWhatWasToldOfThem(string between)
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await AcceptedBatchAsync(world, 6);
        await SeededAssignments.EveryoneAsync(world.Database, IngestionWorld.Domain);
        var reader = await world.PersonAsync("zqx-active");
        var counts = new ProgressCounts(world.DataSource);
        var first = await counts.ReadAsync(reader, IngestionWorld.Domain, Limit, Token);
        var told = await world.AsSuperuserAsync(ToldOfTheCampaign);
        _ = await world.AsSuperuserAsync(between);
        await EmptyItemsAsync(world, batch, 1);

        var second = await counts.ReadAsync(reader, IngestionWorld.Domain, Limit, Token);

        // Five are left, one less than published: a publication of before the told ones were kept says them of the six it counted.
        Assert.Equal(first.Campaign, second.Campaign);
        Assert.Equal("{0,0,6,0,6,6}", await world.AsSuperuserAsync(PublishedOfTheCampaign));
        Assert.Equal(told, await world.AsSuperuserAsync(ToldOfTheCampaign));
    }

    [DatabaseFact]
    public async Task OpinionAboutToBeGivenIsWeighedWithTheCounts()
    {
        await using var world = await IngestionWorld.CreateAsync();
        _ = await AcceptedBatchAsync(world, 1);
        await SeededAssignments.EveryoneAsync(world.Database, IngestionWorld.Domain);
        var reader = await world.PersonAsync("zqx-active");
        var opinion = new KeptOpinion("{}", "zqx-digest", default);
        List<KeptOpinion> weighed = [];
        var counts = new ProgressCounts(world.DataSource, (_, given, _, _) => { weighed.AddRange(given); return []; });
        await using var transaction = await ContentTransaction.BeginAsync(world.DataSource, ContentActor.Person(reader), IngestionWorld.Domain, Token);

        _ = await counts.TellCampaignAsync(transaction.AsCustodyScope(), reader, IngestionWorld.Domain, Limit, _ => opinion, Token);

        Assert.Same(opinion, Assert.Single(weighed));
    }

    [DatabaseFact]
    public async Task BrokenChainPublishesNothingAndSaysTheReadingWasNotRecorded()
    {
        await using var world = await IngestionWorld.CreateAsync();
        _ = await AcceptedBatchAsync(world, 1);
        await SeededAssignments.EveryoneAsync(world.Database, IngestionWorld.Domain);
        var reader = await world.PersonAsync("zqx-active");
        _ = await world.AsSuperuserAsync(ChangeTheFirstEvent);
        Assert.Equal(1, (await new CustodyVerifier(world.DataSource, TimeProvider.System).VerifyAsync(Token)).FirstInconsistent?.Sequence);

        var read = await new ProgressCounts(world.DataSource).ReadAsync(reader, IngestionWorld.Domain, Limit, Token);

        Assert.Equal((ProgressOutcome.NotRecorded, 0, null), (read.Outcome, read.Batches.Count, read.Campaign));
        Assert.Equal(0L, await world.AsSuperuserAsync("SELECT count(*) FROM content.published_count"));
    }

    private static (ProgressOutcome Outcome, int? Number, bool? Open, ToldCampaign? Counts) StateOf(ProgressRead read) =>
        (read.Outcome, read.Campaign?.Number, read.Campaign?.Open, read.Campaign is { } campaign ? campaign.Counts with { Told = CampaignNumbers.None, Highest = 0, Fallen = false } : null);

    private static async Task<long> AcceptedBatchAsync(BatchesWorld world, int items)
    {
        var batch = await IngestionWorld.OpenAsync(world);
        for (var item = 0; item < items; item++)
        {
            _ = await IngestionWorld.AddPseudonymizedItemAsync(world, batch);
        }

        Assert.Equal(BatchOutcome.Accepted, (await IngestionWorld.AcceptAsync(world, batch)).Outcome);
        return batch;
    }

    // The first items of the batch, taken all before the first is emptied, each emptied by the curator.
    private static async Task EmptyItemsAsync(BatchesWorld world, long batch, int count)
    {
        List<long> items = [];
        for (var offset = 0; offset < count; offset++)
        {
            items.Add((long)(await world.AsSuperuserAsync("SELECT id FROM content.item_text WHERE batch_id = @batch ORDER BY id OFFSET @offset LIMIT 1", ("batch", batch), ("offset", offset)))!);
        }

        var curator = ContentActor.Person(await world.PersonAsync("zqx-curator"));
        foreach (var item in items)
        {
            var emptying = await new ContentEmptier(world.DataSource).EmptyAsync(new ItemEmptying(curator, IngestionWorld.Domain, item, EmptyingMotive.ContractRequirement, "PROT-2026/0431"), Token);
            Assert.Equal(EmptyingOutcome.Emptied, emptying.Outcome);
        }
    }
}
