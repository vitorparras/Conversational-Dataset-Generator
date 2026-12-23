using Core.Persistence.Content;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Ingestion;

/// <summary>
/// The counts of a batch are read over a source of connections, for a batch that is positive, and a batch with no item yet, or none at all, has no version and no item counted
/// (issue 101).
/// </summary>
[Trait("Category", "Database")]
public sealed class BatchCountsReadingTests
{
    [Fact]
    public void CountsAreNotReadWithoutASourceOfConnections()
    {
        var refused = Assert.Throws<ArgumentNullException>(() => new BatchCounts(null!));

        Assert.Equal("dataSource", refused.ParamName);
    }

    [Fact]
    public async Task CountsAreNotReadWithoutWhoReadsThem()
    {
        await using var dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d");
        var counts = new BatchCounts(dataSource);

        var refused = Assert.Throws<ArgumentNullException>(() => { _ = counts.ReadAsync(null!, IngestionWorld.Domain, 1, TestContext.Current.CancellationToken); });

        Assert.Equal("actor", refused.ParamName);
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(-1L)]
    public async Task CountsOfABatchThatIsNotPositiveAreRefusedAtTheCallItselfBeforeAnyTask(long batchId)
    {
        await using var dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d");
        var counts = new BatchCounts(dataSource);

        var refused = Assert.Throws<ArgumentOutOfRangeException>(() => { _ = counts.ReadAsync(ContentActor.Of(SystemWork.GuaranteeCheck), IngestionWorld.Domain, batchId, TestContext.Current.CancellationToken); });

        Assert.Equal("batchId", refused.ParamName);
    }

    [DatabaseFact]
    public async Task ABatchThatDoesNotExistReadsWithNoVersionNoItemsAndNoneWithheld()
    {
        await using var world = await IngestionWorld.CreateAsync();

        var counts = await new BatchCounts(world.DataSource).ReadAsync(ContentActor.Of(SystemWork.GuaranteeCheck), IngestionWorld.Domain, 9_999_999, TestContext.Current.CancellationToken);

        Assert.Null(counts.SanitizationVersion);
        Assert.Equal((0L, 0L, 0L), (counts.Items, counts.SanitizedItems, counts.WithheldItems));
        Assert.Empty(counts.Steps);
    }

    [DatabaseFact]
    public async Task BatchWithNoItemHasNoVersionNoItemsAndNoMarkers()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await IngestionWorld.OpenAsync(world);

        var counts = await new BatchCounts(world.DataSource).ReadAsync(ContentActor.Of(SystemWork.GuaranteeCheck), IngestionWorld.Domain, batch, TestContext.Current.CancellationToken);

        Assert.Null(counts.SanitizationVersion);
        Assert.Equal((0L, 0L), (counts.Items, counts.SanitizedItems));
        Assert.Empty(counts.Markers);
        Assert.Empty(counts.Steps);
    }
}
