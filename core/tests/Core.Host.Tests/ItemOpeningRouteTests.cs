using System.Globalization;
using System.Net;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content;
using Core.Persistence.Content.Reading;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Host.Tests;

/// <summary>
/// The stock read through its real routes when two openings of the same text meet, of which one shows the text and the other answers 409 with no reading, and the origin of the
/// material, which the screens of the stock filter by and never open.
/// </summary>
[Trait("Category", "Database")]
public sealed class ItemOpeningRouteTests
{
    private const string Readings = "SELECT count(*)::text FROM public.custody_event WHERE step = 'pseudonymized_text_read'";
    private const string WaitingForTheTurn = "SELECT count(*)::text FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock' AND wait_event = 'advisory'";

    // The turn of a person on an item, as the opening takes it.
    private const string TakeTheTurn = "SELECT pg_advisory_xact_lock(hashtext('item_reading:' || @person), hashtext(@item::text))";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The second opening is whole between the count the first one made and its reading, which is where the first finds the text already opened.
    [DatabaseFact]
    public async Task TextOpenedMeanwhileFromTheSamePageAnswersConflictWithTheButtonAndReadsNothing()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var (item, marker) = await world.ItemAsync();
        var meanwhile = new List<Reply>();
        world.BeforeTheNextKey(async () => meanwhile.Add(await OpenAsync(world, item)));

        var late = await OpenAsync(world, item);

        var opened = Assert.Single(meanwhile);
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.Conflict), (opened.Status, late.Status));
        Assert.Contains($"zqx {marker} zqx", opened.Page, StringComparison.Ordinal);
        AssertRepeated(late.Page, marker);
        Assert.Equal("1", await world.ScalarAsync(Readings));
    }

    // The test holds the turn of the person on the item, so both requests counted the readings and stand waiting before either reads.
    [DatabaseFact]
    public async Task TwoSimultaneousOpeningsOfTheSameTextShowItOnceAndRecordOneReading()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var (item, marker) = await world.ItemAsync();
        await using var holder = new NpgsqlConnection(world.Submissions.Database.SuperuserConnectionString);
        await holder.OpenAsync(Token);
        await using var turn = await holder.BeginTransactionAsync(Token);
        await using var take = new NpgsqlCommand(TakeTheTurn, holder, turn);
        _ = take.Parameters.AddWithValue("person", world.Curator);
        _ = take.Parameters.AddWithValue("item", item);
        _ = await take.ExecuteNonQueryAsync(Token);

        Task<Reply>[] openings = [OpenAsync(world, item), OpenAsync(world, item)];
        await BothWaitAsync(world);
        await turn.RollbackAsync(Token);
        var answers = await Task.WhenAll(openings).WaitAsync(Patience, Token);

        var shown = Assert.Single(answers, answer => answer.Status == HttpStatusCode.OK);
        var repeated = Assert.Single(answers, answer => answer.Status == HttpStatusCode.Conflict);
        Assert.Contains($"zqx {marker} zqx", shown.Page, StringComparison.Ordinal);
        AssertRepeated(repeated.Page, marker);
        Assert.Equal("1", await world.ScalarAsync(Readings));
    }

    [DatabaseFact]
    public async Task ItemWhoseGrantEndsBeforeTheCountIsForbiddenAndNotToldThePageWasSentAgain()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var (item, _) = await world.ItemAsync();
        var opened = await OpenAsync(world, item);

        var refused = await SubmissionContention.BeforeTheCountAsync(
            world.Submissions,
            () => OpenAsync(world, item, seen: "1"),
            () => SeededGrants.RevokeAsync(world.Submissions.Database, world.Curator, SubmissionWorld.NameOf(SubmissionWorld.Domain)));

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.Forbidden), (opened.Status, refused.Status));
        Assert.Contains(WithoutGrantScreen.Explained, refused.Page, StringComparison.Ordinal);
        Assert.Equal("1", await world.ScalarAsync(Readings));
    }

    [DatabaseFact]
    public async Task OriginOfTheMaterialStaysSealedInTheStockThatFiltersByIt()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var batch = Assert.NotNull((await world.Submissions.SubmitAsync(SubmissionWorld.Request())).Batch);
        await world.Submissions.AcceptReviewedAsync(batch);
        var item = long.Parse(await world.ScalarAsync($"SELECT min(item_id)::text FROM content.item_listing WHERE batch_id = {batch}"), CultureInfo.InvariantCulture);
        var address = ScreenPaths.CollectionItemOf(item);

        var all = await world.GetAsync(ScreenPaths.Collection);
        var declared = await world.GetAsync($"{ScreenPaths.Collection}?{CollectionScreen.OriginKey}=declarada");
        var unknown = await world.GetAsync($"{ScreenPaths.Collection}?{CollectionScreen.OriginKey}=desconhecida");
        var facts = await world.GetAsync(address);
        var opened = await world.Submissions.OriginEventsAsync();
        var stored = await world.ScalarAsync($"SELECT position(convert_to('{SubmissionWorld.Origin}', 'UTF8') IN origin)::text FROM content.batch_origin WHERE batch_id = {batch}");
        var unsealed = await world.Submissions.Reader.ReadAsync(
            new ContentRead(ContentActor.Person(SubmissionWorld.Person), ContentColumns.Origin, SubmissionWorld.Domain, batch), Token);

        Assert.All(new[] { all, declared, unknown, facts }, reply => Assert.Equal(HttpStatusCode.OK, reply.Status));
        Assert.All(new[] { all, declared, unknown, facts }, reply => Assert.DoesNotContain(SubmissionWorld.Origin, reply.Page, StringComparison.Ordinal));
        Assert.All(new[] { all, declared }, reply => Assert.Contains($"href=\"{address}\"", reply.Page, StringComparison.Ordinal));
        Assert.DoesNotContain($"href=\"{address}\"", unknown.Page, StringComparison.Ordinal);
        Assert.Empty(opened);
        Assert.Equal(("0", SubmissionWorld.Origin), (stored, unsealed.Text));
    }

    // Each opening comes from a page that saw no reading.
    private static Task<Reply> OpenAsync(ReversalScreensWorld world, long item, string seen = "0") =>
        world.PostAsync(
            ScreenPaths.CollectionItemOf(item),
            new Dictionary<string, string>(StringComparer.Ordinal) { [ItemScreen.VersionKey] = ItemScreen.OpenVersion, [ItemScreen.SeenKey] = seen });

    private static void AssertRepeated(string page, string marker)
    {
        Assert.Contains(ItemScreen.RepeatedNote, page, StringComparison.Ordinal);
        Assert.Contains($"name=\"{ItemScreen.SeenKey}\" value=\"1\"", page, StringComparison.Ordinal);
        Assert.Contains($"value=\"{ItemScreen.OpenVersion}\"", page, StringComparison.Ordinal);
        Assert.DoesNotContain(marker, page, StringComparison.Ordinal);
    }

    private static async Task BothWaitAsync(ReversalScreensWorld world)
    {
        var deadline = DateTimeOffset.UtcNow.Add(Patience);
        while (await world.ScalarAsync(WaitingForTheTurn) != "2")
        {
            Assert.True(DateTimeOffset.UtcNow < deadline, "The openings never waited for the turn of the person on the item.");
            await Task.Delay(50, Token);
        }
    }
}
