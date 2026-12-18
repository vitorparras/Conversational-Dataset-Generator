using Core.Persistence.Content;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>What the emptying and the reading of its record refuse: what is missing or out of its bound on the way in, by name, and a motive that is not one of the two an emptying has.</summary>
public sealed class EmptyingGuardTests
{
    private const string Protocol = "PROT-2026/0042";

    // The shape of the event and its immutability keep such a reason out, so both are taken away in the database of the test.
    private const string ReasonThatIsNotAMotive =
        "ALTER TABLE public.custody_event DROP CONSTRAINT custody_event_emptying_shape; ALTER TABLE public.custody_event DISABLE TRIGGER custody_event_never_changed; "
        + "UPDATE public.custody_event SET reason = 'administrative_act' WHERE step = 'item_emptied'";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task EmptyingRefusesByNameWhatIsMissingOrNotPositive()
    {
        using var dataSource = Unreachable();
        var emptier = new ContentEmptier(dataSource);
        var request = new ItemEmptying(ContentActor.Person(1), 1, 1, EmptyingMotive.ContractRequirement, Protocol);

        Assert.Equal(
            ["dataSource", "request", "request.DomainId", "request.ItemId"],
            [
                Assert.Throws<ArgumentNullException>(() => new ContentEmptier(null!)).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => emptier.EmptyAsync(null!, Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => emptier.EmptyAsync(request with { DomainId = 0 }, Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => emptier.EmptyAsync(request with { ItemId = 0 }, Token))).ParamName,
            ]);
    }

    [Fact]
    public async Task RecordOfAnEmptyingRefusesTheDomainBeforeTheItem()
    {
        using var dataSource = Unreachable();

        var refused = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => new EmptiedItemReader(dataSource).ReadAsync(ContentActor.Person(1), 0, 0, Token));

        Assert.Equal("domainId", refused.ParamName);
    }

    [Fact]
    public void MapForAnItemThatWasEmptiedIsRefusedWithTheWordsOfWhoeverOperates() =>
        Assert.Equal("O item foi esvaziado: nenhum mapa é gravado para ele; nada foi gravado.", new ItemEmptiedException().Message);

    [DatabaseFact]
    [Trait("Category", "Database")]
    public async Task EmptyingForAReasonThatIsNotAMotiveIsRefusedAndTheItemIsNotEmptied()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (curator, item) = await ItemAsync(world);

        var refused = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => EmptyAsync(world, curator, item, (EmptyingMotive)99));

        Assert.StartsWith("The motive is not one an emptying may give.", refused.Message, StringComparison.Ordinal);
        Assert.False((bool)(await world.OwnerInDomainAsync(1, "SELECT emptied_at IS NOT NULL FROM content.item_text WHERE id = @id", ("id", item)))!);
    }

    [DatabaseFact]
    [Trait("Category", "Database")]
    public async Task RecordWhoseEventCarriesAReasonThatIsNotAMotiveIsNotRead()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (curator, item) = await ItemAsync(world);
        _ = await EmptyAsync(world, curator, item, EmptyingMotive.ContractRequirement);
        Assert.Equal(1, await world.AsSuperuserAsync(ReasonThatIsNotAMotive));

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => new EmptiedItemReader(world.DataSource).ReadAsync(world.Actor, 1, item, Token));

        Assert.Equal("The event of an emptying carries a reason that is not a motive.", refused.Message);
    }

    private static async Task<(long Curator, long Item)> ItemAsync(ContentWorld world) =>
        (await world.PersonAsync("zqx-curator"), await world.Writer.AddPseudonymizedItemAsync(1, ItemTexts.PseudonymizedItem("bruto zqx", "sanitizado zqx", "pseudonimizado zqx"), Token));

    private static Task<EmptyingResult> EmptyAsync(ContentWorld world, long curator, long item, EmptyingMotive motive) =>
        world.Emptier.EmptyAsync(new ItemEmptying(ContentActor.Person(curator), 1, item, motive, Protocol), Token);

    private static NpgsqlDataSource Unreachable() => NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d");
}
