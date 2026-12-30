using System.Globalization;
using Core.Persistence.Content.Writing;
using Core.Persistence.Custody.Verification;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Ingestion;

/// <summary>
/// The writing of a group of pseudonymized items in one transaction: whatever statement of whatever item is refused, nothing of the group stays and the writing tells the item it was at, or
/// that it knows none when what stopped it is of no item; a group that met another writing is written again whole, with one event for each item, in the order of the items. Each test has a
/// database of its own.
/// </summary>
[Trait("Category", "Database")]
public sealed class ItemGroupTests
{
    private const int Size = 5;

    /// <summary>The index of the item each test refuses, neither the first nor the last of the group.</summary>
    private const int Refused = 2;

    private const string Events = "SELECT coalesce(string_agg(item_id::text, ',' ORDER BY sequence), '') FROM public.custody_event WHERE step = 'item_cleared'";

    /// <summary>The items, the maps, the markers of the items, the markers held, the clearances and their events, read as the superuser, which no row policy holds.</summary>
    private const string Left =
        "SELECT (SELECT count(*) FROM content.item_text) || ',' || (SELECT count(*) FROM content.reversal_map) || ',' || (SELECT count(*) FROM content.item_marker) || ',' "
        + "|| (SELECT count(*) FROM content.marker_in_use) || ',' || (SELECT count(*) FROM content.item_cleared) || ',' "
        + "|| (SELECT count(*) FROM public.custody_event WHERE step = 'item_cleared')";

    /// <summary>What the trigger does at the refused item: another writing took the link of the chain first.</summary>
    private const string ChainTaken = "RAISE EXCEPTION 'zqx' USING ERRCODE = '23505', CONSTRAINT = 'custody_event_previous_digest_key'";

    /// <summary>What the trigger does at the refused item: the server ends the session, as it does when it is stopped.</summary>
    private const string SessionEnded = "PERFORM pg_catalog.pg_terminate_backend(pg_catalog.pg_backend_pid()); PERFORM pg_catalog.pg_sleep(30)";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseTheory]
    [InlineData("content.item_text", "")]
    [InlineData("content.reversal_map", "")]
    [InlineData("content.marker_in_use", "")]
    [InlineData("content.item_marker", "")]
    [InlineData("content.item_cleared", "")]
    [InlineData("public.custody_event", "WHEN (NEW.step = 'item_cleared')")]
    public async Task GroupRefusedInTheMiddleLeavesNothingAndTellsTheItemItWasAt(string table, string condition)
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await IngestionWorld.OpenAsync(world);
        await RefuseOnceAsync(world, (table, condition), Raising("P0001"));
        int? at = -1;

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.RealWriter.AddPseudonymizedItemsAsync(
            IngestionWorld.Domain, GroupOf(batch, PseudonymizedTexts.Draw(Size)) with { At = index => at = index }, Token));

        Assert.Equal(("P0001", Refused, "0,0,0,0,0,0"), (refused.SqlState, at, await LeftAsync(world)));
    }

    [DatabaseTheory]
    [InlineData("40001")]
    [InlineData("40P01")]
    public async Task GroupThatMeetsAnotherWritingIsWrittenAgainWholeWithOneEventForEachItemInOrder(string conflict)
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await IngestionWorld.OpenAsync(world);
        await RefuseOnceAsync(world, ("public.custody_event", "WHEN (NEW.step = 'item_cleared')"), Raising(conflict));

        var written = await world.RealWriter.AddPseudonymizedItemsAsync(IngestionWorld.Domain, GroupOf(batch, PseudonymizedTexts.Draw(Size)), Token);

        var verified = await new CustodyVerifier(world.DataSource, TimeProvider.System).VerifyAsync(Token);
        Assert.Empty(written.Taken);
        Assert.Equal(written.ItemIds.Order(), written.ItemIds);
        Assert.Equal(
            (string.Join(',', written.ItemIds.Select(id => id.ToString(CultureInfo.InvariantCulture))), "5,5,5,5,5,5", true),
            ((string?)await world.ScalarAsync(Events), await LeftAsync(world), verified.Passed));
    }

    [DatabaseFact]
    public async Task MarkerAnotherBatchHoldsLeavesNothingOfTheGroupAndIsNamedWithTheItemItIsOf()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var markers = PseudonymizedTexts.Draw(Size);
        Assert.Empty(await world.RealWriter.ReserveMarkersAsync(IngestionWorld.Domain, await IngestionWorld.OpenAsync(world), [markers[Refused]], Token));
        var batch = await IngestionWorld.OpenAsync(world);
        int? at = -1;

        var written = await world.RealWriter.AddPseudonymizedItemsAsync(IngestionWorld.Domain, GroupOf(batch, markers) with { At = index => at = index }, Token);

        Assert.Equal([markers[Refused]], written.Taken);
        Assert.Empty(written.ItemIds);
        Assert.Equal((Refused, "0,0,0,1,0,0"), (at, await LeftAsync(world)));
    }

    // The second attempt passes every statement and is refused by the commit: neither the item the first attempt stopped at nor any other is the one that failed.
    [DatabaseTheory]
    [InlineData("RAISE EXCEPTION 'zqx' USING ERRCODE = '40001'")]
    [InlineData("RAISE EXCEPTION 'zqx' USING ERRCODE = '40P01'")]
    [InlineData(ChainTaken)]
    [InlineData("RAISE EXCEPTION 'zqx' USING ERRCODE = '23505', CONSTRAINT = 'custody_event_pkey'")]
    public async Task CommitRefusedAfterAConflictTellsThatItKnowsNoItem(string conflict)
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await IngestionWorld.OpenAsync(world);
        await RefuseOnceAsync(world, ("public.custody_event", "WHEN (NEW.step = 'item_cleared')"), conflict);
        await world.AsSuperuserAsync(
            "CREATE FUNCTION public.zqx_refuse_commit() RETURNS trigger LANGUAGE plpgsql AS $f$ BEGIN RAISE EXCEPTION 'zqx' USING ERRCODE = 'P0002'; END $f$; "
            + "CREATE CONSTRAINT TRIGGER zqx_refuse_commit AFTER INSERT ON content.item_text DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION public.zqx_refuse_commit()");
        int? at = -1;

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.RealWriter.AddPseudonymizedItemsAsync(
            IngestionWorld.Domain, GroupOf(batch, PseudonymizedTexts.Draw(Size)) with { At = index => at = index }, Token));

        Assert.Equal(("P0002", null, "0,0,0,0,0,0"), (refused.SqlState, at, await LeftAsync(world)));
    }

    [DatabaseFact]
    public async Task SessionEndedInTheMiddleOfTheGroupTellsThatItKnowsNoItem()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await IngestionWorld.OpenAsync(world);
        await RefuseOnceAsync(world, ("content.item_text", ""), SessionEnded);
        int? at = -1;

        _ = await Assert.ThrowsAnyAsync<NpgsqlException>(() => world.RealWriter.AddPseudonymizedItemsAsync(
            IngestionWorld.Domain, GroupOf(batch, PseudonymizedTexts.Draw(Size)) with { At = index => at = index }, Token));

        Assert.Equal((null, "0,0,0,0,0,0"), (at, await LeftAsync(world)));
    }

    [DatabaseFact]
    public async Task RefusalOfAStatementOfNoItemTellsThatItKnowsNoItem()
    {
        await using var world = await IngestionWorld.CreateAsync();
        await using var connection = await world.DataSource.OpenConnectionAsync(Token);
        await using var batch = connection.CreateBatch();
        int? at = -1;
        var statements = new GroupStatements(batch, index => at = index);
        _ = statements.Add(0, "SELECT 1");
        batch.BatchCommands.Add(new NpgsqlBatchCommand("SELECT 1 / 0"));

        _ = await Assert.ThrowsAsync<PostgresException>(() => statements.RunAsync(Token));

        Assert.Null(at);
    }

    // The batch declares no form, so each of its items counts as a conversation of its own, and the database refuses the marker at the second item that holds it.
    [DatabaseFact]
    public async Task MarkerOfTwoItemsOfTheGroupOutsideAConversationIsRefusedAndLeavesNothingOfTheGroup()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await IngestionWorld.OpenAsync(world);
        var markers = PseudonymizedTexts.Draw(Size);
        markers[Refused] = markers[0];
        int? at = -1;

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.RealWriter.AddPseudonymizedItemsAsync(
            IngestionWorld.Domain, GroupOf(batch, markers) with { At = index => at = index }, Token));

        Assert.Equal(
            ("CE005", "a marker of an item outside a conversation is held by no other item", Refused, "0,0,0,0,0,0"), (refused.SqlState, refused.MessageText, at, await LeftAsync(world)));
    }

    /// <summary>A group of the batch with one item for each marker.</summary>
    private static NewItemGroup GroupOf(long batch, string[] markers) => new(batch, [.. markers.Select(marker => PseudonymizedTexts.Holding(marker))]);

    private static string Raising(string error) => $"RAISE EXCEPTION 'zqx' USING ERRCODE = '{error}'";

    private static async Task<string?> LeftAsync(ContentWorld world) => (string?)await world.AsSuperuserInDomainAsync(IngestionWorld.Domain, Left);

    /// <summary>
    /// Makes the insert of the row of the refused item fail once as the statement given says, by the superuser: the rows are counted in a sequence that the rollback does not undo, so the attempt
    /// that follows, if there is one, passes.
    /// </summary>
    private static async Task RefuseOnceAsync(ContentWorld world, (string Table, string Condition) rows, string refusal) => _ = await world.AsSuperuserAsync(
        "CREATE SEQUENCE public.zqx_rows; "
        + "CREATE FUNCTION public.zqx_refuse_once() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
        + $"BEGIN IF pg_catalog.nextval('public.zqx_rows') = {Refused + 1} THEN {refusal}; END IF; RETURN NEW; END $f$; "
        + $"CREATE TRIGGER zqx_refuse_once BEFORE INSERT ON {rows.Table} FOR EACH ROW {rows.Condition} EXECUTE FUNCTION public.zqx_refuse_once()");
}
