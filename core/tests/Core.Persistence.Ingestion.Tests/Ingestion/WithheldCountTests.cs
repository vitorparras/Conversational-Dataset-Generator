using Core.Persistence.Content;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Custody;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Ingestion;

/// <summary>
/// How many items of a batch are withheld, for its detail: the items not emptied that are not cleared for the version they hold, a number alone, read while the batch is open as after.
/// Every test checks first that the triggers holding the clearance fire for every role, builds the withheld item by a write of its text, shows it withheld, and turns nothing off.
/// </summary>
[Trait("Category", "Database")]
public sealed class WithheldCountTests
{
    private const string WithholdItem = "UPDATE content.item_text SET sanitized_text = sanitized_text WHERE id = @id";
    private const string Count = "SELECT public.batch_withheld_count(@batch, @domain)";
    /// <summary>The scope of the session, with unset both for a setting the connection never had and for one given back empty.</summary>
    private const string Scope = "SELECT coalesce(nullif(pg_catalog.current_setting('app.content_scope', true), ''), 'unset')";
    private const int OtherDomain = 2;

    /// <summary>Whether the count runs as its owner, whether every role may call it, whether the application may, and the path it runs with.</summary>
    private const string Privileges =
        "SELECT concat_ws(',', p.prosecdef::text, pg_catalog.has_function_privilege('public', p.oid, 'EXECUTE')::text, "
        + "pg_catalog.has_function_privilege('app', p.oid, 'EXECUTE')::text, p.proconfig::text) "
        + "FROM pg_catalog.pg_proc p WHERE p.oid = 'public.batch_withheld_count(bigint, integer)'::regprocedure";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task TheDetailOfAnOpenBatchTellsHowManyOfItsItemsAreWithheld()
    {
        await using var world = await CountWorldAsync();
        var batch = await IngestionWorld.OpenAsync(world);
        var first = await IngestionWorld.AddPseudonymizedItemAsync(world, batch);
        _ = await IngestionWorld.AddPseudonymizedItemAsync(world, batch);
        var third = await IngestionWorld.AddPseudonymizedItemAsync(world, batch);
        _ = await world.AsSuperuserAsync(WithholdItem, ("id", first));
        _ = await world.AsSuperuserAsync(WithholdItem, ("id", third));
        Assert.Equal(2L, await WithheldAsync(world, batch));

        var counts = await new BatchCounts(world.DataSource).ReadAsync(ContentActor.Of(SystemWork.GuaranteeCheck), IngestionWorld.Domain, batch, Token);

        Assert.Equal((2L, 3L), (counts.WithheldItems, counts.Items));
    }

    [DatabaseFact]
    public async Task ABatchWithEveryItemClearedTellsNoneWithheld()
    {
        await using var world = await CountWorldAsync();
        var batch = await IngestionWorld.OpenAsync(world);
        _ = await IngestionWorld.AddPseudonymizedItemAsync(world, batch);
        _ = await IngestionWorld.AddPseudonymizedItemAsync(world, batch);
        Assert.Equal(0L, await WithheldAsync(world, batch));

        var counts = await new BatchCounts(world.DataSource).ReadAsync(ContentActor.Of(SystemWork.GuaranteeCheck), IngestionWorld.Domain, batch, Token);

        Assert.Equal((0L, 2L), (counts.WithheldItems, counts.Items));
    }

    [DatabaseFact]
    public async Task AnEmptiedItemIsNotCountedAsWithheldThoughItHoldsNoClearance()
    {
        await using var world = await CountWorldAsync();
        var batch = await IngestionWorld.OpenAsync(world);
        _ = await IngestionWorld.AddPseudonymizedItemAsync(world, batch);
        var emptied = await IngestionWorld.AddPseudonymizedItemAsync(world, batch);
        Assert.Equal(BatchOutcome.Accepted, (await IngestionWorld.AcceptAsync(world, batch)).Outcome);
        var emptying = await new ContentEmptier(world.DataSource).EmptyAsync(
            new ItemEmptying(ContentActor.Person(await world.PersonAsync("zqx-curator")), IngestionWorld.Domain, emptied, EmptyingMotive.ContractRequirement, "PROT-2026/0999"), Token);

        // The emptying writes the texts, so the emptied item holds no clearance: only the count of the detail leaves it out.
        Assert.Equal((EmptyingOutcome.Emptied, 1L), (emptying.Outcome, await WithheldAsync(world, batch)));

        var counts = await new BatchCounts(world.DataSource).ReadAsync(ContentActor.Of(SystemWork.GuaranteeCheck), IngestionWorld.Domain, batch, Token);

        Assert.Equal((0L, 1L), (counts.WithheldItems, counts.Items));
    }

    [DatabaseFact]
    public async Task TheCountAnswersNoneOutsideTheDeclaredDomain()
    {
        await using var world = await CountWorldAsync();
        var batch = await IngestionWorld.OpenAsync(world);
        var item = await IngestionWorld.AddPseudonymizedItemAsync(world, batch);
        _ = await world.AsSuperuserAsync(WithholdItem, ("id", item));
        Assert.Equal(1L, await WithheldAsync(world, batch));

        var undeclared = (long)(await world.AsSuperuserAsync(Count, ("batch", batch), ("domain", IngestionWorld.Domain)))!;
        var counts = await new BatchCounts(world.DataSource).ReadAsync(ContentActor.Of(SystemWork.GuaranteeCheck), IngestionWorld.Domain, batch, Token);

        Assert.Equal((0L, 1L), (undeclared, counts.WithheldItems));
    }

    [DatabaseFact]
    public async Task TheCountOfABatchLeavesOutTheWithheldItemsOfAnotherBatch()
    {
        await using var world = await CountWorldAsync();
        var held = await IngestionWorld.OpenAsync(world);
        var item = await IngestionWorld.AddPseudonymizedItemAsync(world, held);
        _ = await world.AsSuperuserAsync(WithholdItem, ("id", item));
        var cleared = await IngestionWorld.OpenAsync(world);
        _ = await IngestionWorld.AddPseudonymizedItemAsync(world, cleared);
        Assert.Equal((1L, 0L), (await WithheldAsync(world, held), await WithheldAsync(world, cleared)));

        var counts = await new BatchCounts(world.DataSource).ReadAsync(ContentActor.Of(SystemWork.GuaranteeCheck), IngestionWorld.Domain, cleared, Token);

        Assert.Equal((0L, 1L), (counts.WithheldItems, counts.Items));
    }

    [DatabaseFact]
    public async Task TheCountOfABatchOfAnotherDomainIsNoneToASessionOfThisDomain()
    {
        await using var world = await CountWorldAsync();
        var batch = await IngestionWorld.OpenFileAsync(world, OtherDomain, 'c');
        var item = (long)(await world.InDomainAsync(OtherDomain, IngestionWorld.PseudonymizedItem, ("domain", OtherDomain), ("batch", batch)))!;
        _ = await world.AsSuperuserAsync(WithholdItem, ("id", item));
        Assert.Equal(1L, await WithheldAsync(world, batch));

        var asked = (long)(await world.InDomainAsync(IngestionWorld.Domain, Count, ("batch", batch), ("domain", OtherDomain)))!;
        var own = (long)(await world.InDomainAsync(OtherDomain, Count, ("batch", batch), ("domain", OtherDomain)))!;

        Assert.Equal((0L, 1L), (asked, own));
    }

    [DatabaseFact]
    public async Task TheCountGivesTheSessionBackTheScopeItHad()
    {
        await using var world = await CountWorldAsync();
        var batch = await IngestionWorld.OpenAsync(world);
        var item = await IngestionWorld.AddPseudonymizedItemAsync(world, batch);
        _ = await world.AsSuperuserAsync(WithholdItem, ("id", item));
        await using var transaction = await ContentTransaction.BeginAsync(world.DataSource, ContentActor.Of(SystemWork.GuaranteeCheck), IngestionWorld.Domain, Token);

        var before = await ScalarAsync(transaction, Scope);
        var counted = await ScalarAsync(transaction, Count, batch);
        var after = await ScalarAsync(transaction, Scope);

        Assert.Equal((1L, before), ((long)counted!, after));
        Assert.NotEqual("system", (string?)after);
    }

    [DatabaseFact]
    public async Task TheCountRunsAsItsOwnerForTheApplicationAloneAndNotForEveryRole()
    {
        await using var world = await CountWorldAsync();

        var granted = (string?)await world.AsSuperuserAsync(Privileges);

        Assert.Equal("true,false,true,{search_path=pg_catalog}", granted);
    }

    private static async Task<BatchesWorld> CountWorldAsync()
    {
        var world = await IngestionWorld.CreateAsync();
        Assert.Equal(ItemTexts.ClearanceTriggersAlways, (string?)await world.AsSuperuserAsync(ItemTexts.ClearanceTriggers));
        return world;
    }

    /// <summary>How many items of the batch hold no clearance for their version, emptied or not, read by the superuser and not by the count under test.</summary>
    private static async Task<long> WithheldAsync(BatchesWorld world, long batch) => (long)(await world.AsSuperuserAsync(ItemTexts.WithheldItems, ("batch", batch)))!;

    /// <summary>The first value of the statement inside the transaction of the session, with the batch and the domain of the tests when it asks for them.</summary>
    private static async Task<object?> ScalarAsync(ContentTransaction transaction, string statement, long? batch = null)
    {
        await using var command = transaction.CreateCommand(statement);
        if (batch is { } id)
        {
            _ = command.Parameters.AddWithValue("batch", id);
            _ = command.Parameters.AddWithValue("domain", IngestionWorld.Domain);
        }

        return await command.ExecuteScalarAsync(Token);
    }
}
