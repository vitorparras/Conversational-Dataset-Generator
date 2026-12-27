using System.Globalization;
using Core.Persistence.Content.Writing;
using Core.Persistence.Custody.Verification;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Ingestion;

/// <summary>
/// The writing of a group of pseudonymized items in one transaction: whatever statement of whatever item is refused, nothing of the group stays and the writing tells the item it was at; a
/// group that met another writing is written again whole, with one event for each item, in the order of the items. Each test has a database of its own.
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
        await RefuseOnceAsync(world, (table, condition), "P0001");
        var at = -1;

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
        await RefuseOnceAsync(world, ("public.custody_event", "WHEN (NEW.step = 'item_cleared')"), conflict);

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
        var at = -1;

        var written = await world.RealWriter.AddPseudonymizedItemsAsync(IngestionWorld.Domain, GroupOf(batch, markers) with { At = index => at = index }, Token);

        Assert.Equal([markers[Refused]], written.Taken);
        Assert.Empty(written.ItemIds);
        Assert.Equal((Refused, "0,0,0,1,0,0"), (at, await LeftAsync(world)));
    }

    // The batch declares no form, so each of its items counts as a conversation of its own, and the database refuses the marker at the second item that holds it.
    [DatabaseFact]
    public async Task MarkerOfTwoItemsOfTheGroupOutsideAConversationIsRefusedAndLeavesNothingOfTheGroup()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await IngestionWorld.OpenAsync(world);
        var markers = PseudonymizedTexts.Draw(Size);
        markers[Refused] = markers[0];
        var at = -1;

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.RealWriter.AddPseudonymizedItemsAsync(
            IngestionWorld.Domain, GroupOf(batch, markers) with { At = index => at = index }, Token));

        Assert.Equal(
            ("CE005", "a marker of an item outside a conversation is held by no other item", Refused, "0,0,0,0,0,0"), (refused.SqlState, refused.MessageText, at, await LeftAsync(world)));
    }

    /// <summary>A group of the batch with one item for each marker.</summary>
    private static NewItemGroup GroupOf(long batch, string[] markers) => new(batch, [.. markers.Select(marker => PseudonymizedTexts.Holding(marker))]);

    private static async Task<string?> LeftAsync(ContentWorld world) => (string?)await world.AsSuperuserInDomainAsync(IngestionWorld.Domain, Left);

    /// <summary>
    /// Makes the insert of the row of the refused item fail once with the error given, by the superuser: the rows are counted in a sequence that the rollback does not undo, so the attempt
    /// that follows, if there is one, passes.
    /// </summary>
    private static Task RefuseOnceAsync(ContentWorld world, (string Table, string Condition) rows, string error) => world.AsSuperuserAsync(
        "CREATE SEQUENCE public.zqx_rows; "
        + "CREATE FUNCTION public.zqx_refuse_once() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
        + $"BEGIN IF pg_catalog.nextval('public.zqx_rows') = {Refused + 1} THEN RAISE EXCEPTION 'zqx' USING ERRCODE = '{error}'; END IF; RETURN NEW; END $f$; "
        + $"CREATE TRIGGER zqx_refuse_once BEFORE INSERT ON {rows.Table} FOR EACH ROW {rows.Condition} EXECUTE FUNCTION public.zqx_refuse_once()");
}
