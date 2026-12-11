using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Ingestion;

/// <summary>
/// The versions of the model and of the contract of the recognizer, kept with the batch (issue 1117): written at the opening, none for a batch that has none,
/// and never changed after, whoever writes.
/// </summary>
public sealed class BatchRecognizerVersionsTests
{
    private const string Versions = "SELECT coalesce(model_version, '-') || '|' || coalesce(contract_version, '-') FROM content.ingestion_batch WHERE id = @id";

    [DatabaseFact]
    public async Task VersionsAreKeptOnOpening()
    {
        await using var world = await IngestionWorld.CreateAsync();

        var batch = await OpenAsync(world, "zqx-model-7", "2");

        Assert.Equal("zqx-model-7|2", await world.AsSuperuserAsync(Versions, ("id", batch)));
    }

    [DatabaseFact]
    public async Task BatchOpenedWithNoVersionHasNone()
    {
        await using var world = await IngestionWorld.CreateAsync();

        var batch = await IngestionWorld.OpenAsync(world);

        Assert.Equal("-|-", await world.AsSuperuserAsync(Versions, ("id", batch)));
    }

    [DatabaseFact]
    public async Task ModelVersionCannotChange()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await OpenAsync(world, "zqx-model-7", "2");

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.AsSuperuserAsync("UPDATE content.ingestion_batch SET model_version = 'zqx-model-8' WHERE id = @id", ("id", batch)));

        Assert.Equal(("CE006", "zqx-model-7|2"), (refused.SqlState, await world.AsSuperuserAsync(Versions, ("id", batch))));
    }

    [DatabaseFact]
    public async Task ContractVersionCannotChange()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await OpenAsync(world, "zqx-model-7", "2");

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.AsSuperuserAsync("UPDATE content.ingestion_batch SET contract_version = '3' WHERE id = @id", ("id", batch)));

        Assert.Equal(("CE006", "zqx-model-7|2"), (refused.SqlState, await world.AsSuperuserAsync(Versions, ("id", batch))));
    }

    [DatabaseFact]
    public async Task VersionOnABatchWithNoneCannotBeAddedLater()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await IngestionWorld.OpenAsync(world);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.AsSuperuserAsync("UPDATE content.ingestion_batch SET model_version = 'zqx-model-7' WHERE id = @id", ("id", batch)));

        Assert.Equal(("CE006", "-|-"), (refused.SqlState, await world.AsSuperuserAsync(Versions, ("id", batch))));
    }

    [DatabaseFact]
    public async Task ModelVersionPastTheLimitIsRefusedAtTheOpening()
    {
        await using var world = await IngestionWorld.CreateAsync();

        var refused = await Assert.ThrowsAsync<PostgresException>(() => OpenAsync(world, new string('m', 129), "2"));

        Assert.Equal(PostgresErrorCodes.CheckViolation, refused.SqlState);
    }

    [DatabaseFact]
    public async Task EmptyContractVersionIsRefusedAtTheOpening()
    {
        await using var world = await IngestionWorld.CreateAsync();

        var refused = await Assert.ThrowsAsync<PostgresException>(() => OpenAsync(world, "zqx-model-7", string.Empty));

        Assert.Equal(PostgresErrorCodes.CheckViolation, refused.SqlState);
    }

    private static async Task<long> OpenAsync(BatchesWorld world, string model, string contract)
    {
        var opened = await IngestionWorld.BatchesOf(world).OpenAsync(
            new BatchOpening(IngestionWorld.Domain, IngestionWorld.Person, null) { ModelVersion = model, ContractVersion = contract }, TestContext.Current.CancellationToken);
        Assert.Equal(BatchOutcome.Opened, opened.Outcome);
        return opened.BatchId!.Value;
    }
}
