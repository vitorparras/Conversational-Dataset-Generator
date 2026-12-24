using Core.Ingestion.Contracts.Measuring;
using Core.Persistence.Content;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Content.Opinions;
using Core.Persistence.Custody.Verification;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Ingestion;

/// <summary>
/// The counts the progress gives are the ones last published (0088): the first reading of a batch publishes, a change of a part by less than the limit keeps the published ones and one of the limit publishes anew, and the
/// domain is the sum of what its batches published, not of what the reading counted, dated from the oldest to the newest of them. The campaign follows the same rule, counted whole for whoever
/// reads, and a chain already broken publishes nothing.
/// </summary>
[Trait("Category", "Database")]
public sealed class ProgressPublicationTests
{
    private const int Limit = 5;
    private const string PublishedParts = "SELECT parts::text FROM content.published_count WHERE batch_id = @batch";
    private const string PublishedOfTheCampaign = "SELECT parts::text FROM content.published_count WHERE campaign_id IS NOT NULL";
    private const string ToldOfTheCampaign = "SELECT coalesce(told::text, '') FROM content.published_count WHERE campaign_id IS NOT NULL";

    private const string ChangeTheFirstEvent =
        "ALTER TABLE public.custody_event DISABLE TRIGGER custody_event_never_changed; UPDATE public.custody_event SET item_id = item_id + 1 WHERE sequence = 1; "
        + "ALTER TABLE public.custody_event ENABLE ALWAYS TRIGGER custody_event_never_changed";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task FirstReadingPublishes()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await AcceptedBatchAsync(world, 2);
        var reader = await world.PersonAsync("zqx-active");

        var read = await new ProgressCounts(world.DataSource).ReadAsync(reader, IngestionWorld.Domain, null, Limit, Token);

        Assert.Equal(new Dictionary<CollectionCondition, long> { [CollectionCondition.Held] = 2 }, read.Conditions);
        Assert.Equal("{2,0,0}", await world.AsSuperuserAsync(PublishedParts, ("batch", batch)));
        Assert.NotNull(read.PublishedAt);
    }

    [DatabaseFact]
    public async Task SmallChangeKeepsThePublishedCount()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await AcceptedBatchAsync(world, 6);
        var reader = await world.PersonAsync("zqx-active");
        var counts = new ProgressCounts(world.DataSource);
        var first = await counts.ReadAsync(reader, IngestionWorld.Domain, batch, Limit, Token);
        await EmptyItemsAsync(world, batch, 1);

        var second = await counts.ReadAsync(reader, IngestionWorld.Domain, batch, Limit, Token);

        // One item emptied moves one from held to emptied: less than the limit, so the reading gives the counts of before and their date.
        Assert.Equal(new Dictionary<CollectionCondition, long> { [CollectionCondition.Held] = 6 }, second.Conditions);
        Assert.Equal(first.PublishedAt, second.PublishedAt);
        Assert.Equal("{6,0,0}", await world.AsSuperuserAsync(PublishedParts, ("batch", batch)));
    }

    [DatabaseFact]
    public async Task ChangeOfTheLimitPublishesAnew()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await AcceptedBatchAsync(world, 6);
        var reader = await world.PersonAsync("zqx-active");
        var counts = new ProgressCounts(world.DataSource);
        var first = await counts.ReadAsync(reader, IngestionWorld.Domain, batch, Limit, Token);
        await EmptyItemsAsync(world, batch, Limit);

        var second = await counts.ReadAsync(reader, IngestionWorld.Domain, batch, Limit, Token);

        // Five emptied move five from held to emptied: each part changed by the limit, so the reading publishes the new counts, with a date after the first.
        Assert.Equal(new Dictionary<CollectionCondition, long> { [CollectionCondition.Held] = 1, [CollectionCondition.Emptied] = Limit }, second.Conditions);
        Assert.True(second.PublishedAt > first.PublishedAt);
        Assert.Equal("{1,5,0}", await world.AsSuperuserAsync(PublishedParts, ("batch", batch)));
    }

    [DatabaseFact]
    public async Task DomainIsTheSumOfThePublishedBatches()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var first = await AcceptedBatchAsync(world, 6);
        var second = await AcceptedBatchAsync(world, 7);
        var reader = await world.PersonAsync("zqx-active");
        var counts = new ProgressCounts(world.DataSource);
        _ = await counts.ReadAsync(reader, IngestionWorld.Domain, null, Limit, Token);
        await EmptyItemsAsync(world, first, 1);

        var read = await counts.ReadAsync(reader, IngestionWorld.Domain, null, Limit, Token);

        Assert.Equal(new Dictionary<CollectionCondition, long> { [CollectionCondition.Held] = 13 }, read.Conditions);
        Assert.Equal([(first, 6L), (second, 7L)], read.ConditionsByBatch.OrderBy(batch => batch.Key).Select(batch => (batch.Key, Assert.Single(batch.Value).Value)));
    }

    [DatabaseTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DomainIsDatedFromTheOldestToTheNewestPublicationOfItsBatches(bool lastBatchFirst)
    {
        await using var world = await IngestionWorld.CreateAsync();
        long[] batches = [await AcceptedBatchAsync(world, 1), await AcceptedBatchAsync(world, 2)];
        var reader = await world.PersonAsync("zqx-active");
        var counts = new ProgressCounts(world.DataSource);
        var older = await counts.ReadAsync(reader, IngestionWorld.Domain, batches[lastBatchFirst ? 1 : 0], Limit, Token);
        var newer = await counts.ReadAsync(reader, IngestionWorld.Domain, batches[lastBatchFirst ? 0 : 1], Limit, Token);

        var read = await counts.ReadAsync(reader, IngestionWorld.Domain, null, Limit, Token);

        Assert.True(newer.PublishedAt > older.PublishedAt);
        Assert.Equal((older.PublishedAt, newer.PublishedAt), (read.PublishedSince, read.PublishedAt));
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

        var first = await counts.ReadAsync(reader, IngestionWorld.Domain, null, Limit, Token);
        var second = await counts.ReadAsync(reader, IngestionWorld.Domain, null, Limit, Token);

        // Of the two items the one who annotates read one, which nobody else is to read: one decided, none waiting, none read twice, and one left.
        Assert.Equal((ProgressOutcome.Read, 1, true, 100, new ToldCampaign(1, 0, 0, 2)), StateOf(first));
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
        var first = await counts.ReadAsync(reader, IngestionWorld.Domain, null, Limit, Token);
        var told = (string)(await world.AsSuperuserAsync(ToldOfTheCampaign))!;
        await EmptyItemsAsync(world, batch, Limit);
        await SeededCampaigns.CloseAsync(world.Database.AppConnectionString, IngestionWorld.Domain);

        var second = await counts.ReadAsync(reader, IngestionWorld.Domain, null, Limit, Token);

        Assert.Equal((ProgressOutcome.Read, 1, true, 100, new ToldCampaign(0, 0, 0, 6)), StateOf(first));
        Assert.Equal((ProgressOutcome.Read, 1, false, 100, new ToldCampaign(0, 0, 0, 1)), StateOf(second));
        Assert.True(second.Campaign!.PublishedAt > first.Campaign!.PublishedAt);
        Assert.Equal("{0,0,1,0,1,1}", await world.AsSuperuserAsync(PublishedOfTheCampaign));
        // What the publication before told goes after what the new one tells.
        Assert.EndsWith("," + told.TrimStart('{'), (string)(await world.AsSuperuserAsync(ToldOfTheCampaign))!, StringComparison.Ordinal);
    }

    [DatabaseTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReadingThatMayNotPublishKeepsTheCountsAndWhatWasToldOfThem(bool withoutWhatWasTold)
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await AcceptedBatchAsync(world, 6);
        await SeededAssignments.EveryoneAsync(world.Database, IngestionWorld.Domain);
        var reader = await world.PersonAsync("zqx-active");
        var counts = new ProgressCounts(world.DataSource);
        var first = await counts.ReadAsync(reader, IngestionWorld.Domain, null, Limit, Token);
        var told = await world.AsSuperuserAsync(ToldOfTheCampaign);
        if (withoutWhatWasTold)
        {
            _ = await world.AsSuperuserAsync("UPDATE content.published_count SET told = NULL WHERE campaign_id IS NOT NULL");
        }

        await EmptyItemsAsync(world, batch, 1);

        var second = await counts.ReadAsync(reader, IngestionWorld.Domain, null, Limit, Token);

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
        var reader = await world.PersonAsync("zqx-active");
        _ = await world.AsSuperuserAsync(ChangeTheFirstEvent);
        Assert.Equal(1, (await new CustodyVerifier(world.DataSource, TimeProvider.System).VerifyAsync(Token)).FirstInconsistent?.Sequence);

        var read = await new ProgressCounts(world.DataSource).ReadAsync(reader, IngestionWorld.Domain, null, Limit, Token);

        Assert.Equal((ProgressOutcome.NotRecorded, 0, null), (read.Outcome, read.Conditions.Count, read.PublishedAt));
        Assert.Equal(0L, await world.AsSuperuserAsync("SELECT count(*) FROM content.published_count"));
    }

    private static (ProgressOutcome Outcome, int? Number, bool? Open, int? PairPercent, ToldCampaign? Counts) StateOf(ProgressRead read) =>
        (read.Outcome, read.Campaign?.Number, read.Campaign?.Open, read.Campaign?.PairPercent, read.Campaign is { } campaign ? campaign.Counts with { Told = CampaignNumbers.None } : null);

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
