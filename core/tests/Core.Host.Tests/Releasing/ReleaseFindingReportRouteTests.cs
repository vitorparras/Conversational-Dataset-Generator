using System.Globalization;
using System.Net;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Submissions;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Releasing;

/// <summary>Who approved an export reports what the audit found in the text of an item, by its place alone, and the production stays stopped until someone else decides.</summary>
[Trait("Category", "Database")]
public sealed class ReleaseFindingReportRouteTests
{
    private const string Written = "000.000.000-01";
    private const string Reports = "SELECT coalesce(string_agg(concat_ws('|', item_id, span_start, span_end, motive, reported_by, state), ',' ORDER BY id), 'none') FROM content.personal_data_report";

    private static readonly Dictionary<string, string> Reporting = new(StringComparer.Ordinal) { [ReleaseFindingScreen.ReportField] = "1" };

    [DatabaseFact]
    public async Task ApproverReportsThePlaceAndTheProductionStaysStopped()
    {
        await using var world = await StoppedAsync();
        var (release, second) = (world.Release, world.Release.Inner.Second);
        var place = await release.Inner.ScalarAsync("SELECT concat_ws('|', item_id, span_start, span_end) FROM content.export_finding ORDER BY id LIMIT 1");

        var sent = await release.AnswerAsync(HttpMethod.Post, await RouteAsync(world), second, Reporting);
        _ = await world.SendAgainAsync();
        _ = await world.MakeAsync();

        Assert.Equal((HttpStatusCode.SeeOther, $"{ScreenPaths.Reports}?{ReportsScreen.ReportedMark}"), (sent.Status, sent.Location));
        Assert.Equal($"{place}|other|{second}|open", await release.Inner.ScalarAsync(Reports));
        Assert.Equal("blocked:10,blocked:5", await world.StatesAsync());
        Assert.NotEmpty(release.Logged);
        Assert.All(release.Logged, line => Assert.DoesNotContain("000.000", line, StringComparison.Ordinal));
    }

    [DatabaseFact]
    public async Task NobodyElseReportsTheFinding()
    {
        await using var world = await StoppedAsync();
        var (release, route) = (world.Release, await RouteAsync(world));
        var third = await ReleaseWorld.PersonAsync(release.Inner, "zqx-terceira", PersonFunctions.Curation, SubmissionWorld.Domain);

        foreach (var person in new[] { release.Inner.Curator, third })
        {
            ReleaseWorld.AssertStatus(HttpStatusCode.NotFound, await release.AnswerAsync(HttpMethod.Post, route, person, Reporting));
        }

        Assert.Equal("none", await release.Inner.ScalarAsync(Reports));
    }

    [DatabaseFact]
    public async Task FindingOutsideTheItemsIsNotReported()
    {
        await using var world = await ProductionWorld.SentAsync();
        await world.Release.DeclareAsync("zqx " + Written);
        _ = await world.MakeAsync();

        var sent = await world.Release.AnswerAsync(HttpMethod.Post, await RouteAsync(world), world.Release.Inner.Second, Reporting);

        Assert.Equal("blocked:10", await world.StatesAsync());
        ReleaseWorld.AssertStatus(HttpStatusCode.Conflict, sent);
        Assert.Contains("corrigido na origem", sent.Page, StringComparison.Ordinal);
        Assert.Equal("none", await world.Release.Inner.ScalarAsync(Reports));
    }

    // The audit does not find it there anymore: the text was opened once to see it, and the page says so without opening it again.
    [DatabaseFact]
    public async Task FindingNoLongerThereIsNotReportedAndItsTextIsReadOnce()
    {
        await using var world = await StoppedAsync();
        var inner = world.Release.Inner;
        await inner.Submissions.Database.ExecuteAsSuperuserAsync(
            "ALTER TABLE content.export_finding DISABLE TRIGGER ALL; UPDATE content.export_finding SET span_end = span_end - 1 WHERE id = (SELECT min(id) FROM content.export_finding)");

        var sent = await world.Release.AnswerAsync(HttpMethod.Post, await RouteAsync(world), inner.Second, Reporting);

        ReleaseWorld.AssertStatus(HttpStatusCode.ServiceUnavailable, sent);
        Assert.Equal("1", await inner.ScalarAsync($"SELECT count(*)::text FROM public.custody_event WHERE step = 'pseudonymized_text_read' AND actor_person_id = {inner.Second}"));
        Assert.Equal("none", await inner.ScalarAsync(Reports));
    }

    // The key is read after the clearance of the item was, which is when the item is written again.
    [DatabaseFact]
    public async Task ItemWrittenAgainDuringTheReportReportsNothingAndSaysSo()
    {
        await using var world = await StoppedAsync();
        var (release, database, route) = (world.Release, world.Release.Inner.Submissions.Database, await RouteAsync(world));
        await database.ExecuteAsSuperuserAsync("ALTER TABLE content.item_cleared DISABLE TRIGGER ALL");
        release.Key.BeforeNextReading = () => database.ExecuteAsSuperuserAsync("UPDATE content.item_cleared SET id = DEFAULT WHERE item_id = (SELECT min(item_id) FROM content.export_finding)");

        var sent = await release.AnswerAsync(HttpMethod.Post, route, release.Inner.Second, Reporting);

        Assert.Null(release.Key.BeforeNextReading);
        ReleaseWorld.AssertStatus(HttpStatusCode.Conflict, sent);
        Assert.Contains("o texto deste item mudou enquanto o relato era gravado, e nada foi relatado.", sent.Page, StringComparison.Ordinal);
        Assert.Equal("none", await release.Inner.ScalarAsync(Reports));
    }

    /// <summary>A production stopped by what is found in the first item.</summary>
    private static async Task<ProductionWorld> StoppedAsync()
    {
        var world = await ProductionWorld.SentAsync("zqx " + Written);
        _ = await world.MakeAsync();
        Assert.Equal("blocked:10", await world.StatesAsync());
        return world;
    }

    private static async Task<string> RouteAsync(ProductionWorld world) => ScreenPaths.ReleaseFindingOf(
        world.Request, long.Parse(await world.Release.Inner.ScalarAsync("SELECT min(id)::text FROM content.export_finding"), CultureInfo.InvariantCulture));
}
