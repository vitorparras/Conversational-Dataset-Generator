using Core.Persistence.Content;
using Core.Persistence.Content.Writing;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Ingestion;

/// <summary>
/// The versions of the model and of the contract of the recognizer, kept with each item (issue 1117, decision 0015): written in the insert of the item, none for an item that has none,
/// and never changed after, whoever writes.
/// </summary>
[Trait("Category", "Database")]
public sealed class ItemRecognizerVersionsTests
{
    private const string MoreThanTheMost =
        "zqx@123456789zqx0123456789zqx0123456789zqx0123456789zqx0123456789zqx0123456789zqx0123456789zqx0123456789zqx0123456789zqx012345678";

    private const string Refusal = "the versions of the recognizer of an item never change after the insert";

    private const string Versions = "SELECT coalesce(model_version, '-') || '|' || coalesce(contract_version, '-') FROM content.item_text WHERE id = @id";

    private static readonly string[] Labels = ["texto-bruto/1/v1", "mapa-reversao/1/v1", "texto-bruto/2/v1", "mapa-reversao/2/v1"];

    [DatabaseFact]
    public async Task VersionsAreKeptWithTheItem()
    {
        await using var world = await IngestionWorld.CreateAsync();

        var item = await AddAsync(world, "zqx-model@7", "2");

        Assert.Equal("zqx-model@7|2", await world.AsSuperuserAsync(Versions, ("id", item)));
    }

    [DatabaseFact]
    public async Task ItemAddedWithNoVersionHasNone()
    {
        await using var world = await IngestionWorld.CreateAsync();

        var item = await AddAsync(world, null, null);

        Assert.Equal("-|-", await world.AsSuperuserAsync(Versions, ("id", item)));
    }

    [DatabaseTheory]
    [InlineData("UPDATE content.item_text SET model_version = 'zqx-model@8' WHERE id = @id")]
    [InlineData("UPDATE content.item_text SET contract_version = '3' WHERE id = @id")]
    public async Task VersionsNeverChangeAfterTheInsert(string change)
    {
        await using var world = await IngestionWorld.CreateAsync();
        var item = await AddAsync(world, "zqx-model@7", "2");

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.AsSuperuserAsync(change, ("id", item)));

        Assert.Equal(("CE006", Refusal, "zqx-model@7|2"), (refused.SqlState, refused.MessageText, await world.AsSuperuserAsync(Versions, ("id", item))));
    }

    [DatabaseFact]
    public async Task VersionOnAnItemWithNoneCannotBeAddedLater()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var item = await AddAsync(world, null, null);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.AsSuperuserAsync("UPDATE content.item_text SET model_version = 'zqx-model@7' WHERE id = @id", ("id", item)));

        Assert.Equal(("CE006", Refusal, "-|-"), (refused.SqlState, refused.MessageText, await world.AsSuperuserAsync(Versions, ("id", item))));
    }

    [DatabaseFact]
    public async Task TheTriggerThatKeepsTheVersionsFiresEvenWhereOrdinaryTriggersAreSkipped()
    {
        await using var world = await IngestionWorld.CreateAsync();

        Assert.Equal("A", await world.ScalarAsync("SELECT tgenabled::text FROM pg_trigger WHERE tgname = 'item_versions_are_never_changed'") as string);
    }

    [DatabaseFact]
    public async Task VersionsOfTheMostCharactersAreKept()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var (model, contract) = ("m@" + new string('1', 126), new string('c', 128));

        var item = await AddAsync(world, model, contract);

        Assert.Equal($"{model}|{contract}", await world.AsSuperuserAsync(Versions, ("id", item)));
    }

    [DatabaseTheory]
    [InlineData("", "2")]
    [InlineData("zqx-model-7", "2")]
    [InlineData("zqx-model@", "2")]
    [InlineData(MoreThanTheMost, "2")]
    [InlineData("zqx-model@7", "")]
    [InlineData("zqx-model@7", MoreThanTheMost)]
    public async Task VersionOutOfShapeIsRefusedAtTheInsert(string model, string contract)
    {
        await using var world = await IngestionWorld.CreateAsync();

        var refused = await Assert.ThrowsAsync<PostgresException>(() => AddAsync(world, model, contract));

        Assert.Equal(PostgresErrorCodes.CheckViolation, refused.SqlState);
    }

    private static async Task<long> AddAsync(BatchesWorld world, string? model, string? contract)
    {
        using var custody = SyntheticCustody.Holding(Labels);
        var batch = await IngestionWorld.OpenAsync(world);
        var item = ItemTexts.Of("texto bruto zqx") with { ModelVersion = model, ContractVersion = contract };
        return await new ContentWriter(world.DataSource, custody.Content).As(ContentActor.Of(SystemWork.GuaranteeCheck)).AddItemTextAsync(IngestionWorld.Domain, batch, item, TestContext.Current.CancellationToken);
    }
}
