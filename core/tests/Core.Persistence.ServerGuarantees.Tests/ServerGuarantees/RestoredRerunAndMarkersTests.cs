using System.Diagnostics.CodeAnalysis;
using Core.Persistence.Content;
using Core.Persistence.Content.Rerun;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>
/// The rerun and the markers in the copy (issue 953): the copy carries the markers held, the markers of each item and a rerun under way, and the load puts them back as they were, though
/// the markers of the items are not of the transaction of the load. The rerun goes on from where the copy left it, as after a worker that died: the item held is taken again once its
/// hold expires, spending a try, and the item concluded is never taken again. Once the window closes, the database refuses again a marker given outside its path.
/// </summary>
[Trait("Category", "Database")]
public sealed class RestoredRerunAndMarkersTests
{
    private const string WithoutEvent = "CE005";

    /// <summary>A second batch accepted in the first domain, the third of the world, written as the superuser with the rules of the birth of a batch put aside.</summary>
    private const string AnotherBatch =
        "ALTER TABLE content.ingestion_batch DISABLE TRIGGER batch_is_born_open; ALTER TABLE content.ingestion_batch DISABLE TRIGGER batch_open_needs_event; "
        + "INSERT INTO content.ingestion_batch (domain_id, state, opened_by, condition, closed_at) SELECT 1, 'accepted', min(id), 'restrita', now() FROM public.person; "
        + "ALTER TABLE content.ingestion_batch ENABLE ALWAYS TRIGGER batch_is_born_open; ALTER TABLE content.ingestion_batch ENABLE ALWAYS TRIGGER batch_open_needs_event";

    /// <summary>The history of <see cref="HistoryHeldUntil"/> with the hold of the second item expired a minute ago.</summary>
    private static readonly string History = HistoryHeldUntil("now() - interval '1 minute'");

    /// <summary>The event of the rerun of the item, which lets its markers change in the same transaction.</summary>
    private const string Resanitized = "INSERT INTO public.custody_event (actor_system, item_kind, item_id, step, reason, reference) "
        + "VALUES (true, 'item_text', @id, 'item_resanitized', 'sanitization_replaced', repeat('0a', 32))";

    private const string GivenByHand = "INSERT INTO content.item_marker (domain_id, item_id, marker, author) VALUES (1, @id, @marker, false)";

    private const string OfItems = "SELECT string_agg(item_id || ':' || marker, ',' ORDER BY item_id, marker) FROM content.item_marker";

    /// <summary>A second request to the same version that queues the item held: the item is already in a request open.</summary>
    private const string OpenItem =
        "WITH r AS (INSERT INTO content.sanitization_rerun (domain_id, target_version, requested_by) SELECT 1, target_version, requested_by FROM content.sanitization_rerun RETURNING id) "
        + "INSERT INTO content.sanitization_rerun_item (domain_id, rerun_id, item_id) SELECT 1, id, 2 FROM r";

    /// <summary>A second request, with no item, written after the first and with the id before it: the table keeps the requests in an order other than the one of their ids.</summary>
    private const string RequestKeptBeforeItsId = "INSERT INTO content.sanitization_rerun (id, domain_id, target_version, requested_by) OVERRIDING SYSTEM VALUE "
        + "SELECT 0, 1, target_version, requested_by FROM content.sanitization_rerun";

    private const string InTheOrderKept = "SELECT pg_catalog.string_agg(id::text, ',' ORDER BY ctid) FROM content.sanitization_rerun";

    /// <summary>The window of a restore opened, as the load opens it, and a marker taken away without the event of its item: the window lets a marker come back, never go.</summary>
    private const string TakenAwayWithTheWindowOpen = "INSERT INTO public.restore_window (state) VALUES ('opened'); "
        + "DO $open$ BEGIN IF NOT public.restore_window_is_open() THEN RAISE EXCEPTION 'the window did not open'; END IF; END $open$; "
        + "DELETE FROM content.item_marker WHERE item_id = 1";

    private static readonly string[] Tables = ["content.marker_in_use", "content.item_marker", "content.sanitization_rerun", "content.sanitization_rerun_item"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    /// The markers held by the first batch and by the third, each given to an item of its batch, and a rerun to the version of the items: the first item concluded, the second held by a
    /// worker until the moment given, the third queued; in one transaction of the superuser, which no row policy holds and whose domain undeclared the guards of the markers let by.
    /// </summary>
    private static string HistoryHeldUntil(string hold) =>
        "INSERT INTO content.marker_in_use (domain_id, batch_id, marker, kind) VALUES (1, 1, 'PESSOA_10000001', 'person'), (1, 3, 'PESSOA_10000003', 'person'); "
        + "INSERT INTO content.item_marker (domain_id, item_id, marker, author) VALUES (1, 1, 'PESSOA_10000001', true), (1, 3, 'PESSOA_10000003', false); "
        + ItemTexts.VersionRow(1) + "; "
        + "WITH r AS (INSERT INTO content.sanitization_rerun (domain_id, target_version, requested_by, requested_at) "
        + $"VALUES (1, '{ItemTexts.Version}', 1, now() - interval '1 hour') RETURNING id) "
        + "INSERT INTO content.sanitization_rerun_item (domain_id, rerun_id, item_id, state, hold_until, concluded_at, result) "
        + "SELECT 1, r.id, v.item, v.state, v.hold, v.concluded, v.result FROM r, (VALUES (1::bigint, 'done', NULL::timestamptz, now() - interval '30 minutes', 'identical'), "
        + $"(2, 'held', {hold}, NULL, NULL), (3, 'queued', NULL, NULL, NULL)) v (item, state, hold, concluded, result)";

    [DatabaseFact]
    public async Task CopyCarriesTheMarkersAndTheRerunUnderWayAsTheDatabaseHasThem()
    {
        await using var copied = await CopiedWorld.CreateAsync(seed: SeedAsync);

        var source = await RowsAsync(copied.World.DataSource);
        var files = await Task.WhenAll(Tables.Select(table => File.ReadAllLinesAsync(Path.Combine(copied.Folder, table + ".jsonl"), Token)));

        Assert.All(source, Assert.NotNull);
        Assert.Equal(source, files.Select(lines => string.Join('|', lines)));
    }

    [DatabaseFact]
    public async Task MarkersAndTheRerunComeBackAsTheCopyHasThemEachItemWithItsOwn()
    {
        await using var copied = await CopiedWorld.CreateAsync(seed: SeedAsync);
        await using var restored = await RestoredCopy.LoadAsync(copied);

        var source = await RowsAsync(copied.World.DataSource);

        Assert.All(source, Assert.NotNull);
        Assert.Equal(source, await RowsAsync(restored.App));
        Assert.Equal("1:PESSOA_10000001,3:PESSOA_10000003", (string?)await InDomainAsync(restored.App, OfItems));
    }

    [DatabaseFact]
    public async Task RestoredRerunTakesTheExpiredHoldSpendingATryThenTheQueuedAndNeverTheConcluded()
    {
        await using var copied = await CopiedWorld.CreateAsync(seed: SeedAsync);
        await using var restored = await RestoredCopy.LoadAsync(copied);
        var reruns = new SanitizationReruns(restored.App, TimeProvider.System);

        var first = await reruns.TakeAsync(1, ItemTexts.Version, Token);
        var second = await reruns.TakeAsync(1, ItemTexts.Version, Token);
        var third = await reruns.TakeAsync(1, ItemTexts.Version, Token);

        Assert.Equal((2L, 1), (Assert.NotNull(first).ItemId, first.Value.Tries));
        Assert.Equal((3L, 0), (Assert.NotNull(second).ItemId, second.Value.Tries));
        Assert.Null(third);
    }

    [DatabaseFact]
    public async Task RestoredDatabaseRefusesASecondOpenEntryOfTheItemUnderWay()
    {
        await using var copied = await CopiedWorld.CreateAsync(seed: SeedAsync);
        await using var restored = await RestoredCopy.LoadAsync(copied);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => OwnerInDomainAsync(restored, null, OpenItem));

        Assert.Equal(("23505", "sanitization_rerun_item_open"), (refused.SqlState, refused.ConstraintName));
    }

    [DatabaseFact]
    public async Task RestoredDatabaseRefusesAMarkerGivenWithoutTheEventOfTheRerunOnceTheWindowCloses()
    {
        await using var copied = await CopiedWorld.CreateAsync(seed: SeedAsync);
        await using var restored = await RestoredCopy.LoadAsync(copied);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => OwnerInDomainAsync(restored, null, GivenByHand, ("id", 3L), ("marker", "PESSOA_10000003")));

        Assert.Equal(
            (WithoutEvent, "the markers of an item are written with the item or with the event of its rerun, in the same transaction"), (refused.SqlState, refused.MessageText));
    }

    [DatabaseFact]
    public async Task RestoredDatabaseRefusesTheMarkerOfAnotherConversationOnceTheWindowCloses()
    {
        await using var copied = await CopiedWorld.CreateAsync(seed: SeedAsync);
        await using var restored = await RestoredCopy.LoadAsync(copied);

        var elsewhere = await Assert.ThrowsAsync<PostgresException>(() => OwnerInDomainAsync(restored, Resanitized, GivenByHand, ("id", 3L), ("marker", "PESSOA_10000001")));
        var sameBatch = await Assert.ThrowsAsync<PostgresException>(() => OwnerInDomainAsync(restored, Resanitized, GivenByHand, ("id", 2L), ("marker", "PESSOA_10000001")));

        Assert.Equal((WithoutEvent, "a marker new to an item is one its batch holds"), (elsewhere.SqlState, elsewhere.MessageText));
        Assert.Equal((WithoutEvent, "a marker of an item outside a conversation is held by no other item"), (sameBatch.SqlState, sameBatch.MessageText));
        Assert.Equal("1:PESSOA_10000001,3:PESSOA_10000003", (string?)await InDomainAsync(restored.App, OfItems));
    }

    [DatabaseFact]
    public async Task OpenWindowStillRefusesAMarkerTakenAwayWithoutTheEventOfItsItem()
    {
        await using var copied = await CopiedWorld.CreateAsync(seed: SeedAsync);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => copied.World.RunAsSuperuserAsync(TakenAwayWithTheWindowOpen));

        Assert.Equal(
            (WithoutEvent, "the markers of an item go only with the event of its emptying or of its rerun, or with its batch rejected, in the same transaction"),
            (refused.SqlState, refused.MessageText));
        Assert.Equal("1:PESSOA_10000001,3:PESSOA_10000003", (string?)await InDomainAsync(copied.World.DataSource, OfItems));
    }

    [DatabaseFact]
    public async Task CopyWritesTheRequestsInTheOrderOfTheirIdsNotInTheOrderTheTableKeepsThem()
    {
        await using var copied = await CopiedWorld.CreateAsync(seed: async world =>
        {
            await SeedAsync(world);
            await world.RunAsSuperuserAsync(RequestKeptBeforeItsId);
        });

        var requests = (await RowsAsync(copied.World.DataSource))[2];
        var lines = await File.ReadAllLinesAsync(Path.Combine(copied.Folder, "content.sanitization_rerun.jsonl"), Token);

        Assert.Equal("1,0", (string?)await InDomainAsync(copied.World.DataSource, InTheOrderKept));
        Assert.Equal(requests, string.Join('|', lines));
        Assert.StartsWith("{\"id\": 0,", lines[0], StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task RestoredRerunLeavesAnItemWhoseHoldHasNotExpiredAndTakesTheQueued()
    {
        await using var copied = await CopiedWorld.CreateAsync(seed: world => SeedAsync(world, HistoryHeldUntil("now() + interval '1 hour'")));
        await using var restored = await RestoredCopy.LoadAsync(copied);
        var reruns = new SanitizationReruns(restored.App, TimeProvider.System);

        var first = await reruns.TakeAsync(1, ItemTexts.Version, Token);
        var second = await reruns.TakeAsync(1, ItemTexts.Version, Token);

        Assert.Equal((3L, 0), (Assert.NotNull(first).ItemId, first.Value.Tries));
        Assert.Null(second);
    }

    /// <summary>Two items in the first batch and one in the third, then the markers and the rerun of <see cref="History"/>.</summary>
    private static Task SeedAsync(FidelityWorld world) => SeedAsync(world, History);

    /// <summary>Two items in the first batch and one in the third, then the markers and the rerun of the history given.</summary>
    private static async Task SeedAsync(FidelityWorld world, string history)
    {
        await world.RunAsSuperuserAsync(AnotherBatch);
        _ = await world.Writer.AddItemTextAsync(1, ItemTexts.Of("texto bruto um zqx", "texto sanitizado um zqx"), Token);
        _ = await world.Writer.AddItemTextAsync(1, ItemTexts.Of("texto bruto dois zqx", "texto sanitizado dois zqx"), Token);
        _ = await world.RealWriter.AddItemTextAsync(1, 3, ItemTexts.Of("texto bruto tres zqx", "texto sanitizado tres zqx"), Token);
        await world.RunAsSuperuserAsync(history);
    }

    private static async Task<string?[]> RowsAsync(NpgsqlDataSource app)
    {
        var rows = new List<string?>();
        foreach (var table in Tables)
        {
            // nosemgrep: sql-concatenation-csharp interpolates only the name of a table of this test, never a value.
            rows.Add((string?)await InDomainAsync(app, $"SELECT pg_catalog.string_agg(pg_catalog.to_jsonb(t)::text, '|' ORDER BY id) FROM {table} t"));
        }

        return [.. rows];
    }

    [SuppressMessage("Security", "CA2100", Justification = "The statements are literals of this test and the names of its tables, never input.")]
    private static async Task<object?> InDomainAsync(NpgsqlDataSource app, string statement)
    {
        await using var transaction = await ContentTransaction.BeginAsync(app, ContentActor.Of(SystemWork.GuaranteeCheck), 1, Token);
        await using var command = transaction.CreateCommand(statement);
        var result = await command.ExecuteScalarAsync(Token);
        await transaction.CommitAsync(Token);
        return result is DBNull ? null : result;
    }

    /// <summary>Runs, as the owner of the restored database and under the first domain, the statement before, when there is one, and the statement in the same transaction.</summary>
    [SuppressMessage("Security", "CA2100", Justification = "The statements are literals of this test, never input.")]
    private static async Task OwnerInDomainAsync(RestoredCopy restored, string? before, string statement, params (string Name, object Value)[] parameters)
    {
        await using var owner = NpgsqlDataSource.Create(restored.Database.OwnerConnectionString);
        await using var transaction = await ContentTransaction.BeginAsync(owner, ContentActor.Of(SystemWork.GuaranteeCheck), 1, Token);
        foreach (var text in new[] { before, statement }.OfType<string>())
        {
            await using var command = transaction.CreateCommand(text);
            foreach (var (name, value) in parameters.Where(parameter => text.Contains("@" + parameter.Name, StringComparison.Ordinal)))
            {
                _ = command.Parameters.AddWithValue(name, value);
            }

            _ = await command.ExecuteNonQueryAsync(Token);
        }

        await transaction.CommitAsync(Token);
    }
}
