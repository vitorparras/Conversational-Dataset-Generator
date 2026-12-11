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
    private const string MoreThanTheMost =
        "zqx0123456789zqx0123456789zqx0123456789zqx0123456789zqx0123456789zqx0123456789zqx0123456789zqx0123456789zqx0123456789zqx0123456789";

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

    [DatabaseTheory]
    [InlineData("UPDATE content.ingestion_batch SET model_version = 'zqx-model-8' WHERE id = @id")]
    [InlineData("UPDATE content.ingestion_batch SET contract_version = '3' WHERE id = @id")]
    public async Task VersionsCannotChangeEvenWhereTheChangeOfTheBatchIsNotWatched(string change)
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await OpenAsync(world, "zqx-model-7", "2");
        await world.Database.RunAsOwnerAsync("ALTER TABLE content.ingestion_batch DISABLE TRIGGER batch_change_needs_event");

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.AsSuperuserAsync(change, ("id", batch)));

        Assert.Equal(("CE006", "zqx-model-7|2"), (refused.SqlState, await world.AsSuperuserAsync(Versions, ("id", batch))));
    }

    [DatabaseFact]
    public async Task VersionOnABatchWithNoneCannotBeAddedLater()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await IngestionWorld.OpenAsync(world);
        await world.Database.RunAsOwnerAsync("ALTER TABLE content.ingestion_batch DISABLE TRIGGER batch_change_needs_event");

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.AsSuperuserAsync("UPDATE content.ingestion_batch SET model_version = 'zqx-model-7' WHERE id = @id", ("id", batch)));

        Assert.Equal(("CE006", "-|-"), (refused.SqlState, await world.AsSuperuserAsync(Versions, ("id", batch))));
    }

    [DatabaseFact]
    public async Task TheTriggerThatKeepsTheVersionsFiresEvenWhereOrdinaryTriggersAreSkipped()
    {
        await using var world = await IngestionWorld.CreateAsync();

        Assert.Equal("A", await world.ScalarAsync("SELECT tgenabled::text FROM pg_trigger WHERE tgname = 'batch_versions_are_never_changed'") as string);
    }

    [DatabaseFact]
    public async Task VersionsOfTheMostCharactersAreKept()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var (model, contract) = (new string('m', 128), new string('c', 128));

        var batch = await OpenAsync(world, model, contract);

        Assert.Equal($"{model}|{contract}", await world.AsSuperuserAsync(Versions, ("id", batch)));
    }

    [DatabaseTheory]
    [InlineData("", "2")]
    [InlineData(MoreThanTheMost, "2")]
    [InlineData("zqx-model-7", "")]
    [InlineData("zqx-model-7", MoreThanTheMost)]
    public async Task VersionEmptyOrPastTheMostCharactersIsRefusedAtTheOpening(string model, string contract)
    {
        await using var world = await IngestionWorld.CreateAsync();

        var refused = await Assert.ThrowsAsync<PostgresException>(() => OpenAsync(world, model, contract));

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
