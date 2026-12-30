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
        Assert.Equal("1", await TextsReadAsync(world));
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
        Assert.Equal("1", await TextsReadAsync(world));
        Assert.Equal("none", await release.Inner.ScalarAsync(Reports));
    }

    // The audit reads every field of the line of the item, and a report only says a place of its text.
    [DatabaseFact]
    public async Task FindingInAnotherFieldOfTheItemIsNotReportedAndItsTextIsReadOnce()
    {
        await using var world = await ProductionWorld.SentAsync();
        var inner = world.Release.Inner;
        await inner.Submissions.Database.ExecuteAsSuperuserAsync(
            "ALTER TABLE content.item_text DISABLE TRIGGER ALL; ALTER TABLE content.item_text DROP CONSTRAINT item_text_author_is_a_marker; "
            + $"UPDATE content.item_text SET position = COALESCE(position, 0), author_marker = '{Written}' WHERE id = (SELECT min(id) FROM content.item_text)");
        _ = await world.MakeAsync();

        var sent = await world.Release.AnswerAsync(HttpMethod.Post, await RouteAsync(world), inner.Second, Reporting);

        Assert.Equal("blocked:10", await world.StatesAsync());
        Assert.Equal("itens.jsonl|true", await inner.ScalarAsync("SELECT file || '|' || (item_id IS NOT NULL) FROM content.export_finding"));
        ReleaseWorld.AssertStatus(HttpStatusCode.Conflict, sent);
        Assert.Contains("corrigido na origem", sent.Page, StringComparison.Ordinal);
        Assert.Equal("1", await TextsReadAsync(world));
        Assert.Equal("none", await inner.ScalarAsync(Reports));
    }

    // Who annotates only reports what is in their own material, and the function changes as the text opens.
    [DatabaseFact]
    public async Task WhoLeavesTheCurationDuringTheReportDoesNotFindTheItem()
    {
        await using var world = await StoppedAsync();
        var (inner, route) = (world.Release.Inner, await RouteAsync(world));
        await inner.Submissions.Database.ExecuteAsSuperuserAsync(
            "ALTER TABLE public.domain_grant DISABLE TRIGGER ALL; "
            + "CREATE FUNCTION public.zqx_leaves() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
            + $"BEGIN UPDATE public.domain_grant SET function_name = '{PersonFunctions.Annotation}' WHERE person_id = NEW.actor_person_id; RETURN NULL; END $f$; "
            + "CREATE TRIGGER zqx_leaves AFTER INSERT ON public.custody_event FOR EACH ROW WHEN (NEW.step = 'pseudonymized_text_read') EXECUTE FUNCTION public.zqx_leaves()");

        var sent = await world.Release.AnswerAsync(HttpMethod.Post, route, inner.Second, Reporting);

        Assert.Equal("1", await TextsReadAsync(world));
        Assert.Equal(PersonFunctions.Annotation, await inner.ScalarAsync($"SELECT string_agg(DISTINCT function_name, ',') FROM public.domain_grant WHERE person_id = {inner.Second}"));
        ReleaseWorld.AssertStatus(HttpStatusCode.NotFound, sent);
        Assert.Equal("none", await inner.ScalarAsync(Reports));
    }

    /// <summary>How many times who approved opened the text of an item.</summary>
    private static Task<string> TextsReadAsync(ProductionWorld world) => world.Release.Inner.ScalarAsync(
        $"SELECT count(*)::text FROM public.custody_event WHERE step = 'pseudonymized_text_read' AND actor_person_id = {world.Release.Inner.Second}");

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
