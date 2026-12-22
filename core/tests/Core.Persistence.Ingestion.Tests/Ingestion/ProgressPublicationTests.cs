using Core.Persistence.Content;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Ingestion;

/// <summary>
/// The counts the progress gives are the ones last published (0088): the first reading of a batch publishes, a change of a part by less than the limit keeps the published ones and one of the limit publishes anew, and the
/// domain is the sum of what its batches published, not of what the reading counted.
/// </summary>
[Trait("Category", "Database")]
public sealed class ProgressPublicationTests
{
    private const int Limit = 5;
    private const string PublishedParts = "SELECT parts::text FROM content.published_count WHERE batch_id = @batch";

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
