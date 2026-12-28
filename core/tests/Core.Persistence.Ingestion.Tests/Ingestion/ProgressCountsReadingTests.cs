using Core.Persistence.Content;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Ingestion;

/// <summary>
/// The counts of a domain, in the project the mutation of the area runs: arguments refused at the call, the batches of each state of the domain alone,
/// and a domain with no batch read empty.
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
    [InlineData(0L, 1, 1, "personId")]
    [InlineData(-1L, 1, 1, "personId")]
    [InlineData(1L, 0, 1, "domainId")]
    [InlineData(1L, -1, 1, "domainId")]
    [InlineData(1L, 1, 0, "limit")]
    [InlineData(1L, 1, -1, "limit")]
    public async Task ArgumentThatIsNotPositiveIsRefusedAtTheCallItselfBeforeAnyTask(long personId, int domainId, int limit, string named)
    {
        await using var dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d");
        var counts = new ProgressCounts(dataSource);

        var refused = Assert.Throws<ArgumentOutOfRangeException>(() => { _ = counts.ReadAsync(personId, domainId, limit, Token); });

        Assert.Equal(named, refused.ParamName);
    }

    [DatabaseFact]
    public async Task BatchesOfTheDomainAreCountedByState()
    {
        await using var world = await IngestionWorld.CreateAsync();
        await AcceptedBatchAsync(world, 2);
        await AcceptedBatchAsync(world, 1);
        _ = await IngestionWorld.OpenAsync(world);
        _ = await IngestionWorld.OpenFileAsync(world, 2, 'a');
        var reader = await world.PersonAsync("zqx-active");

        var read = await new ProgressCounts(world.DataSource).ReadAsync(reader, IngestionWorld.Domain, 1, Token);

        Assert.Equal((ProgressOutcome.Read, 1L), (read.Outcome, await world.ScalarAsync(MetricsEvents)));
        Assert.Equal(new Dictionary<BatchState, long> { [BatchState.Accepted] = 2, [BatchState.Open] = 1 }, read.Batches);
    }

    [DatabaseFact]
    public async Task DomainWithNoBatchIsReadEmptyAndRecorded()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var reader = await world.PersonAsync("zqx-active");

        var read = await new ProgressCounts(world.DataSource).ReadAsync(reader, IngestionWorld.Domain, 1, Token);

        Assert.Equal((ProgressOutcome.Read, 0, 1L), (read.Outcome, read.Batches.Count, await world.ScalarAsync(MetricsEvents)));
    }

    private static async Task AcceptedBatchAsync(BatchesWorld world, int items)
    {
        var batch = await IngestionWorld.OpenAsync(world);
        for (var item = 0; item < items; item++)
        {
            _ = await IngestionWorld.AddPseudonymizedItemAsync(world, batch);
        }

        Assert.Equal(BatchOutcome.Accepted, (await IngestionWorld.AcceptAsync(world, batch)).Outcome);
    }
}
