using Core.Persistence.Content;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Ingestion;

/// <summary>
/// The counts of a domain, in the project the mutation of the area runs: arguments refused at the call, the items of each condition summed over the batches, the batches of each state for the
/// domain whole and none for one batch, a domain with no batch read empty, and a batch the domain does not hold not found and not recorded.
/// </summary>
[Trait("Category", "Database")]
public sealed class ProgressCountsReadingTests
{
    private const string MetricsEvents = "SELECT count(*) FROM public.custody_event WHERE step = 'metrics_read'";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void CountsAreNotReadWithoutASourceOfConnections()
    {
        var refused = Assert.Throws<ArgumentNullException>(() => new ProgressCounts(null!));

        Assert.Equal("dataSource", refused.ParamName);
    }

    [Theory]
    [InlineData(0L, 1, null, 1, "personId")]
    [InlineData(-1L, 1, null, 1, "personId")]
    [InlineData(1L, 0, null, 1, "domainId")]
    [InlineData(1L, -1, null, 1, "domainId")]
    [InlineData(1L, 1, 0L, 1, "batchId")]
    [InlineData(1L, 1, -1L, 1, "batchId")]
    [InlineData(1L, 1, null, 0, "limit")]
    [InlineData(1L, 1, null, -1, "limit")]
    public async Task ArgumentThatIsNotPositiveIsRefusedAtTheCallItselfBeforeAnyTask(long personId, int domainId, long? batchId, int limit, string named)
    {
        await using var dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d");
        var counts = new ProgressCounts(dataSource);

        var refused = Assert.Throws<ArgumentOutOfRangeException>(() => { _ = counts.ReadAsync(personId, domainId, batchId, limit, Token); });

        Assert.Equal(named, refused.ParamName);
    }

    [Fact]
    public async Task BatchThatIsNotPositiveIsRefusedSayingABatchIsNamedByAPositiveIdentifier()
    {
        await using var dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d");

        var refused = Assert.Throws<ArgumentOutOfRangeException>(() => { _ = new ProgressCounts(dataSource).ReadAsync(1, 1, 0, 1, Token); });

        Assert.Equal((0L, true), (refused.ActualValue, refused.Message.StartsWith("A batch is named by a positive identifier.", StringComparison.Ordinal)));
    }

    [DatabaseFact]
    public async Task CountsOfTheDomainSumTheBatchesAndCountEachStateAndThoseOfOneBatchAreItsOwnWithNoState()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var first = await AcceptedBatchAsync(world, 2);
        var second = await AcceptedBatchAsync(world, 1);
        _ = await IngestionWorld.OpenAsync(world);
        var reader = await world.PersonAsync("zqx-active");
        var counts = new ProgressCounts(world.DataSource);

        var ofTheDomain = await counts.ReadAsync(reader, IngestionWorld.Domain, null, 1, Token);
        var ofTheFirst = await counts.ReadAsync(reader, IngestionWorld.Domain, first, 1, Token);

        Assert.Equal((ProgressOutcome.Read, ProgressOutcome.Read), (ofTheDomain.Outcome, ofTheFirst.Outcome));
        Assert.Equal(new Dictionary<CollectionCondition, long> { [CollectionCondition.Held] = 3 }, ofTheDomain.Conditions);
        Assert.Equal([(first, 2L), (second, 1L)], ofTheDomain.ConditionsByBatch.OrderBy(batch => batch.Key).Select(batch => (batch.Key, Assert.Single(batch.Value).Value)));
        Assert.Equal(new Dictionary<BatchState, long> { [BatchState.Accepted] = 2, [BatchState.Open] = 1 }, ofTheDomain.Batches);
        Assert.Equal(new Dictionary<CollectionCondition, long> { [CollectionCondition.Held] = 2 }, ofTheFirst.Conditions);
        Assert.Equal([first], ofTheFirst.ConditionsByBatch.Keys);
        Assert.Empty(ofTheFirst.Batches);
        Assert.Equal(2L, await world.ScalarAsync(MetricsEvents));
    }

    [DatabaseFact]
    public async Task DomainWithNoBatchIsReadEmptyAndRecorded()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var reader = await world.PersonAsync("zqx-active");

        var read = await new ProgressCounts(world.DataSource).ReadAsync(reader, IngestionWorld.Domain, null, 1, Token);

        Assert.Equal((ProgressOutcome.Read, 0, 0, 0, 1L), (read.Outcome, read.Conditions.Count, read.ConditionsByBatch.Count, read.Batches.Count, await world.ScalarAsync(MetricsEvents)));
    }

    [DatabaseFact]
    public async Task BatchTheDomainDoesNotHoldIsNotFoundAndRecordsNothing()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var ofTheOther = await IngestionWorld.OpenFileAsync(world, 2, 'a');
        var reader = await world.PersonAsync("zqx-active");

        var read = await new ProgressCounts(world.DataSource).ReadAsync(reader, IngestionWorld.Domain, ofTheOther, 1, Token);

        Assert.Equal((ProgressOutcome.NotFound, 0, 0L), (read.Outcome, read.Conditions.Count, await world.ScalarAsync(MetricsEvents)));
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
}
