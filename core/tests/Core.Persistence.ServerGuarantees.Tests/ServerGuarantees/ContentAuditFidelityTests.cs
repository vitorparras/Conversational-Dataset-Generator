using Core.Persistence.Content;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Content.Reading;
using Core.Persistence.Custody;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>
/// The map of the content tables against the real server (#60, part 2): each read of protected content is seen by the server and recorded in the
/// chain in the same number, and a read that skips the point of reading shows as a difference, which is how the forgotten path is found.
/// </summary>
[Trait("Category", "Database")]
public sealed class ContentAuditFidelityTests
{
    [DatabaseFact]
    public async Task ReadsThroughThePointOfReadingAreSeenAsManyTimesAsTheChainRecordsThem()
    {
        var from = DateTimeOffset.UtcNow.AddMinutes(-1);
        var token = TestContext.Current.CancellationToken;
        await using var world = await FidelityWorld.CreateAsync();
        var item = await world.Writer.AddItemTextAsync(1, ItemTexts.Of("texto bruto sintetico zqx", "texto sanitizado sintetico zqx"), token);
        var map = await world.Writer.AddReversalMapAsync(1, item, "mapa sintetico zqx", token);
        _ = await world.Reader.ReadAsync(new ContentRead(ContentActor.Of(SystemWork.GuaranteeCheck), ContentColumns.RawText, 1, item), token);
        _ = await world.Reader.ReadAsync(new ContentRead(ContentActor.Of(SystemWork.GuaranteeCheck), ContentColumns.SanitizedText, 1, item), token);
        _ = await world.Reader.ReadAsync(new ContentRead(ContentActor.Of(SystemWork.GuaranteeCheck), ContentColumns.Entries, 1, map), token);

        var differences = await AuditFidelity.DifferencesAsync(world.DataSource, from);

        Assert.DoesNotContain(differences, difference => difference.Role == "app");
    }

    [DatabaseFact]
    public async Task EmptyingIsSeenAsOneUpdateOfTheItemAndOneOfItsMapAndNoReadOfATextWhenTheChainRecordsIt()
    {
        var from = DateTimeOffset.UtcNow.AddMinutes(-1);
        var token = TestContext.Current.CancellationToken;
        await using var world = await FidelityWorld.CreateAsync();
        await world.MakeCuratorAsync();
        var item = await world.Writer.AddItemTextAsync(1, ItemTexts.Of("texto bruto sintetico zqx", "texto sanitizado sintetico zqx"), token);
        _ = await world.Writer.AddReversalMapAsync(1, item, "mapa sintetico zqx", token);
        var person = (long)(await world.InDomainAsync(1, "SELECT id FROM public.person WHERE name = 'zqx-active'"))!;

        var emptied = await new ContentEmptier(world.DataSource).EmptyAsync(new ItemEmptying(ContentActor.Person(person), 1, item, EmptyingMotive.ContractRequirement, "PROT-2026/0042"), token);

        var differences = await AuditFidelity.DifferencesAsync(world.DataSource, from);
        Assert.Equal((EmptyingOutcome.Emptied, 0), (emptied.Outcome, differences.Count(difference => difference.Role == "app")));
    }

    [DatabaseFact]
    public async Task ReadThatSkipsThePointOfReadingIsADifferenceNamingTheTable()
    {
        var from = DateTimeOffset.UtcNow.AddMinutes(-1);
        var token = TestContext.Current.CancellationToken;
        await using var world = await FidelityWorld.CreateAsync();
        var item = await world.Writer.AddItemTextAsync(1, ItemTexts.Of("texto bruto sintetico zqx"), token);
        _ = await world.Reader.ReadAsync(new ContentRead(ContentActor.Of(SystemWork.GuaranteeCheck), ContentColumns.RawText, 1, item), token);
        _ = await world.InDomainAsync(1, "SELECT raw_text FROM content.item_text WHERE id = @id", ("id", item));

        var differences = await AuditFidelity.DifferencesAsync(world.DataSource, from);

        var difference = Assert.Single(differences, found => found.Role == "app");
        Assert.Equal(("content.item_text", 2, 1, null), (difference.Table, difference.Seen, difference.Recorded, difference.KnownGap));
    }

    // The clearance of an item with a version reads the item in its trigger and records its access, so it counts on both sides and the read that skips the point of reading still shows.
    [DatabaseFact]
    public async Task TheClearanceOfAnItemIsSeenAndRecordedOnceAndAReadThatSkipsThePointOfReadingStillShows()
    {
        var from = DateTimeOffset.UtcNow.AddMinutes(-1);
        var token = TestContext.Current.CancellationToken;
        await using var world = await FidelityWorld.CreateAsync();
        var item = await world.Writer.AddItemTextAsync(1, ItemTexts.Of("texto bruto sintetico zqx", "texto sanitizado sintetico zqx"), token);
        _ = await world.Reader.ReadAsync(new ContentRead(ContentActor.Of(SystemWork.GuaranteeCheck), ContentColumns.RawText, 1, item), token);
        _ = await world.InDomainAsync(1, "SELECT raw_text FROM content.item_text WHERE id = @id", ("id", item));

        var differences = await AuditFidelity.DifferencesAsync(world.DataSource, from);

        var difference = Assert.Single(differences, found => found.Role == "app");
        Assert.Equal(("content.item_text", 3, 2, null), (difference.Table, difference.Seen, difference.Recorded, difference.KnownGap));
    }

    // The event is taken out the only way left, by the superuser with the triggers of the chain switched off; the reading the server saw stays and is accused.
    [DatabaseFact]
    public async Task ReadWithItsEventSuppressedIsAccusedByTheComparison()
    {
        var from = DateTimeOffset.UtcNow.AddMinutes(-1);
        var token = TestContext.Current.CancellationToken;
        await using var world = await FidelityWorld.CreateAsync();
        await world.RunAsOwnerAsync(SeededGrants.FollowingTheRegistry);
        var person = (long)(await world.InDomainAsync(1, "SELECT id FROM public.person WHERE name = 'zqx-active'"))!;
        var item = await world.Writer.AddItemTextAsync(1, ItemTexts.Of("texto bruto sintetico zqx"), token);
        _ = await world.Reader.ReadAsync(new ContentRead(ContentActor.Of(SystemWork.GuaranteeCheck), ContentColumns.RawText, 1, item), token);
        var read = await world.Reader.ReadAsync(new ContentRead(ContentActor.Person(person), ContentColumns.RawText, 1, item), token);
        await world.RunAsSuperuserAsync(
            "ALTER TABLE public.custody_event DISABLE TRIGGER ALL; DELETE FROM public.custody_event WHERE reference LIKE 'concessao/%'; ALTER TABLE public.custody_event ENABLE TRIGGER ALL");

        var differences = await AuditFidelity.DifferencesAsync(world.DataSource, from);

        var difference = Assert.Single(differences, found => found.Role == "app");
        Assert.Equal((ContentReadOutcome.Read, "content.item_text", 2, 1), (read.Outcome, difference.Table, difference.Seen, difference.Recorded));
    }

    [DatabaseFact]
    public async Task QueriesOfTheExportThatOpenNoTextAskForNoEventInTheLogOfTheServer()
    {
        var from = DateTimeOffset.UtcNow.AddMinutes(-1);
        var token = TestContext.Current.CancellationToken;
        await using var world = await FidelityWorld.CreateAsync();
        var item = await world.Writer.AddItemTextAsync(1, ItemTexts.Of("texto bruto sintetico zqx"), token);
        await RunTheTextFreeQueriesOfTheExportAsync(world, item);
        _ = await world.Reader.ReadAsync(new ContentRead(ContentActor.Of(SystemWork.GuaranteeCheck), ContentColumns.RawText, 1, item), token);

        var differences = await AuditFidelity.DifferencesAsync(world.DataSource, from);

        Assert.DoesNotContain(differences, difference => difference.Role == "app");
    }

    [DatabaseFact]
    public async Task ReadWithNoEventBesideTheQueriesOfTheExportThatOpenNoTextIsStillADifference()
    {
        var from = DateTimeOffset.UtcNow.AddMinutes(-1);
        var token = TestContext.Current.CancellationToken;
        await using var world = await FidelityWorld.CreateAsync();
        var item = await world.Writer.AddItemTextAsync(1, ItemTexts.Of("texto bruto sintetico zqx"), token);
        await RunTheTextFreeQueriesOfTheExportAsync(world, item);
        _ = await world.InDomainAsync(1, "SELECT raw_text FROM content.item_text WHERE id = @id", ("id", item));
        await RunTheTextFreeQueriesOfTheExportAsync(world, item);
        _ = await world.Reader.ReadAsync(new ContentRead(ContentActor.Of(SystemWork.GuaranteeCheck), ContentColumns.RawText, 1, item), token);

        var differences = await AuditFidelity.DifferencesAsync(world.DataSource, from);

        var difference = Assert.Single(differences, found => found.Role == "app");
        Assert.Equal(("content.item_text", 2, 1, null), (difference.Table, difference.Seen, difference.Recorded, difference.KnownGap));
    }

    // The server logs a query when it starts, so none of them needs a row to find.
    private static async Task RunTheTextFreeQueriesOfTheExportAsync(FidelityWorld world, long item)
    {
        long[] items = [item];
        string[] none = [];
        _ = await world.InDomainAsync(1, ContentQueries.ReadExportItems, ("campaign", 1L));
        _ = await world.InDomainAsync(1, ContentQueries.ReadSetDigest, ("campaign", 1L));
        _ = await world.InDomainAsync(1, ContentQueries.ReadExportStructure, ("items", items));
        _ = await world.InDomainAsync(1, ContentQueries.ReadExportMaps, ("items", items));
        _ = await world.InDomainAsync(1, ContentQueries.ReadExportRequests, ("size", 1), ("skip", 0));
        _ = await world.InDomainAsync(1, ContentQueries.CloseExportRequestCheck, ("id", 1L), ("outcome", "clear"), ("codes", none), ("kinds", none));
    }
}
