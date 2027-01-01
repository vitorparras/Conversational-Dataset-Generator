using System.Globalization;
using System.Net;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Content.Reporting;
using Core.Persistence.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;

namespace Core.Host.Tests;

/// <summary>
/// The queue of the reports of personal data behind the real gates: only the curation of the domain reaches it and decides, the detail opens no text until it is asked and then
/// records one reading, the rejection stays with who made it and changes no text, and the audit sees the steps and never the span.
/// </summary>
[Trait("Category", "Database")]
public sealed class ReportScreensRouteTests
{
    private const string Missing = "/zqx-nao-existe-1310";
    private const string Span = "zqxsigilo";
    private const string Text = $"zqx {Span} fim";

    private const string Readings =
        "SELECT count(*)::text FROM public.custody_event WHERE step IN ('raw_text_read', 'sanitized_text_read', 'pseudonymized_text_read', 'occurrences_read', 'origin_read')";

    private const string Refusals =
        "SELECT coalesce(string_agg(concat_ws('|', actor_person_id, reason, reference), ',' ORDER BY sequence), '') FROM public.custody_event WHERE step = 'access_refused'";

    private const string Decisions = "SELECT coalesce(string_agg(concat_ws('|', id, state, decided_by), ',' ORDER BY id), '') FROM content.personal_data_report";

    private const string Clearances = "SELECT string_agg(concat_ws(':', item_id, id), ',' ORDER BY id) FROM content.item_cleared";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task OnlyCurationOfTheDomainDecides()
    {
        await using var world = await ReversalScreensWorld.StartAsync(refusals: true);
        var (report, _) = await ReportedAsync(world);
        var before = await world.ScalarAsync(Clearances);

        var missing = await world.GetAsync(Missing, ReversalScreensWorld.Annotator);
        var annotating = await world.PostAsync(ScreenPaths.ReportRejectionOf(report), Nothing, ReversalScreensWorld.Annotator);
        var ofAnother = await world.PostAsync(ScreenPaths.ReportRejectionOf(report), Nothing, world.Other);
        var refused = (await world.ScalarAsync(Refusals), await world.ScalarAsync(Decisions));
        var curating = await world.PostAsync(ScreenPaths.ReportRejectionOf(report), Nothing);
        var again = await world.PostAsync(ScreenPaths.ReportRejectionOf(report), Nothing, world.Second);

        Assert.All(new[] { missing, annotating, ofAnother }, reply => Assert.Equal(HttpStatusCode.NotFound, reply.Status));
        Assert.Equal(HeadingOf(missing), HeadingOf(annotating));
        Assert.Equal(HeadingOf(missing), HeadingOf(ofAnother));
        Assert.Equal(($"{ReversalScreensWorld.Annotator}|route_not_reached|relatos/id/rejeitar,{world.Other}|route_not_reached|relatos/id/rejeitar", $"{report}|open"), refused);
        Assert.Equal((HttpStatusCode.SeeOther, $"{ScreenPaths.Reports}?{ReportsScreen.RejectedMark}"), (curating.Status, curating.Location));
        Assert.Equal(HttpStatusCode.Conflict, again.Status);
        Assert.Contains(ReportScreen.DecidedNote, again.Page, StringComparison.Ordinal);
        Assert.Equal($"{report}|rejected|{world.Curator}", await world.ScalarAsync(Decisions));
        Assert.Equal(before, await world.ScalarAsync(Clearances));
    }

    [DatabaseFact]
    public async Task OpeningTheDetailReadsNothingAndOpeningTheSpanRecordsOne()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var (report, item) = await ReportedAsync(world);

        var facts = await world.GetAsync(ScreenPaths.ReportOf(report));
        var unread = await world.ScalarAsync(Readings);
        var opened = await world.PostAsync(ScreenPaths.ReportOf(report), Seen(0));
        var again = await world.PostAsync(ScreenPaths.ReportOf(report), Seen(0));

        Assert.Equal((HttpStatusCode.OK, "0"), (facts.Status, unread));
        Assert.Contains($"Item {item}</a>", facts.Page, StringComparison.Ordinal);
        Assert.Contains("Lugar descrito", facts.Page, StringComparison.Ordinal);
        Assert.DoesNotContain(Span, facts.Page, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, opened.Status);
        Assert.Contains($"zqx <mark>{Span}</mark> fim", opened.Page, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Conflict, again.Status);
        Assert.DoesNotContain(Span, again.Page, StringComparison.Ordinal);
        Assert.Equal("1", await world.ScalarAsync(Readings));
    }

    [DatabaseFact]
    public async Task ReportOfAnotherDomainOpensNothing()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var (report, _) = await ReportedAsync(world);

        var facts = await world.GetAsync(ScreenPaths.ReportOf(report), world.Other);
        var asked = await world.PostAsync(ScreenPaths.ReportOf(report), Seen(0), world.Other);
        var listed = await world.GetAsync(ScreenPaths.Reports, world.Other);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.OK), (facts.Status, asked.Status, listed.Status));
        Assert.DoesNotContain($"Relato {report}", facts.Page + asked.Page + listed.Page.Replace('\u00A0', ' '), StringComparison.Ordinal);
        Assert.Equal("0", await world.ScalarAsync(Readings));
    }

    [DatabaseFact]
    public async Task WhoLosesTheGrantBeforeTheCountIsRefusedAndNotToldThePageWasSentAgain()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var (report, _) = await ReportedAsync(world);
        var opened = await world.PostAsync(ScreenPaths.ReportOf(report), Seen(0));

        var refused = await SubmissionContention.BeforeTheCountAsync(
            world.Submissions,
            () => world.PostAsync(ScreenPaths.ReportOf(report), Seen(1)),
            () => SeededGrants.RevokeAsync(world.Submissions.Database, world.Curator, SubmissionWorld.NameOf(SubmissionWorld.Domain)));

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.Forbidden), (opened.Status, refused.Status));
        Assert.Contains(WithoutGrantScreen.Explained, refused.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task ReportRejectedMovesToItsStateInTheList()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var (report, _) = await ReportedAsync(world);
        var rejectedList = $"{ScreenPaths.Reports}?{ReportsScreen.StateKey}=rejeitado";

        var open = await world.GetAsync(ScreenPaths.Reports);
        var none = await world.GetAsync(rejectedList);
        var sent = await world.PostAsync(ScreenPaths.ReportRejectionOf(report), Nothing);
        var back = await world.GetAsync(sent.Location!);
        var rejected = await world.GetAsync(rejectedList);

        Assert.Contains(ScreenPaths.ReportOf(report), open.Page, StringComparison.Ordinal);
        Assert.DoesNotContain(ScreenPaths.ReportOf(report), none.Page, StringComparison.Ordinal);
        Assert.Contains(ReportsScreen.RejectedNote, back.Page, StringComparison.Ordinal);
        Assert.Contains("0 abertos, 0 confirmados, 1 rejeitado", back.Page, StringComparison.Ordinal);
        Assert.DoesNotContain(ScreenPaths.ReportOf(report), back.Page, StringComparison.Ordinal);
        Assert.Contains(ScreenPaths.ReportOf(report), rejected.Page, StringComparison.Ordinal);
        Assert.DoesNotContain(Span, open.Page + back.Page + rejected.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task RejectionTheChainDoesNotTakeLeavesTheReportOpen()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var (report, _) = await ReportedAsync(world);
        await world.RefuseInTheChainAsync("report_rejected");

        var refused = await world.PostAsync(ScreenPaths.ReportRejectionOf(report), Nothing);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.Status);
        Assert.Contains(ReportRejectionScreen.NotRecordedNote, refused.Page, StringComparison.Ordinal);
        Assert.Equal($"{report}|open", await world.ScalarAsync(Decisions));
    }

    [DatabaseFact]
    public async Task ReportOfAnEmptiedItemOpensNoTextAndCanStillBeRejected()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var (report, item) = await ReportedAsync(world);
        var emptied = await ItemEmptyingDesk.On(world.Submissions.DataSource).EmptyAsync(
            world.Curator, new ItemEmptyingDesk.EmptyingRequest(SubmissionWorld.Domain, item, EmptyingMotive.RemovalRequestedBySubject, "PROT-2026/0613"), Token);
        Assert.Equal(EmptyingOutcome.Emptied, emptied.Outcome);

        var asked = await world.PostAsync(ScreenPaths.ReportOf(report), Seen(0));
        var rejected = await world.PostAsync(ScreenPaths.ReportRejectionOf(report), Nothing);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.SeeOther), (asked.Status, rejected.Status));
        Assert.Contains(ItemScreen.NoText, asked.Page, StringComparison.Ordinal);
        Assert.DoesNotContain(Span, asked.Page, StringComparison.Ordinal);
        Assert.Equal("0", await world.ScalarAsync(Readings));
    }

    [DatabaseFact]
    public async Task AuditSeesTheStepsAndNeitherItNorTheLogHasTheSpan()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var (report, item) = await ReportedAsync(world);
        _ = await world.PostAsync(ScreenPaths.ReportOf(report), Seen(0));
        _ = await world.PostAsync(ScreenPaths.ReportRejectionOf(report), Nothing);
        var (confirmed, another) = await ReportedAsync(world);
        var asked = await world.PostAsync(ScreenPaths.ReportConfirmationOf(confirmed), Seen(0));
        var decided = await world.PostAsync(ScreenPaths.ReportConfirmationOf(confirmed), Replacing(confirmed));
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.SeeOther), (asked.Status, decided.Status));
        Assert.DoesNotContain(Span, decided.Location, StringComparison.Ordinal);
        await world.Submissions.Database.RunAsOwnerAsync("INSERT INTO public.person (name, function_name) VALUES ('zqx-auditoria', 'Auditoria')");
        var auditor = long.Parse(await world.ScalarAsync("SELECT id::text FROM public.person WHERE name = 'zqx-auditoria'"), CultureInfo.InvariantCulture);

        var events = await world.GetAsync(ScreenPaths.Events, auditor);
        var refusals = await world.GetAsync($"{ScreenPaths.Events}?{EventsScreen.RefusalsKey}={EventsScreen.Yes}", auditor);
        var queue = await world.GetAsync(ScreenPaths.Reports, auditor);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.NotFound), (events.Status, queue.Status));
        Assert.Contains($"Relatou dado pessoal no item {item} (relato {report})", events.Page, StringComparison.Ordinal);
        Assert.Contains($"Rejeitou o relato {report}, do item {item}", events.Page, StringComparison.Ordinal);
        Assert.Contains($"Confirmou o relato {confirmed}, do item {another}", events.Page, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, refusals.Status);
        Assert.DoesNotContain($"relato {report}", refusals.Page, StringComparison.Ordinal);
        Assert.DoesNotContain(Span, events.Page, StringComparison.Ordinal);
        Assert.NotEmpty(world.Log.Lines);
        Assert.DoesNotContain(world.Log.Lines, line => line.Contains(Span, StringComparison.Ordinal));
        Assert.Equal("0", await world.ScalarAsync($"SELECT count(*)::text FROM public.custody_event WHERE custody_event::text LIKE '%{Span}%'"));
    }

    private static readonly Dictionary<string, string> Nothing = [];

    private static Dictionary<string, string> Replacing(long report) => new(StringComparer.Ordinal)
    {
        [ReportConfirmationScreen.ReportsKey] = report.ToString(CultureInfo.InvariantCulture),
        [ReportConfirmationScreen.MarkerKeyOf(1)] = "pessoa",
    };

    private static Dictionary<string, string> Seen(int readings) => new(StringComparer.Ordinal) { [ItemScreen.SeenKey] = readings.ToString(CultureInfo.InvariantCulture) };

    /// <summary>A report of the middle word of an item of the first domain, recorded as who annotates it, and the item.</summary>
    private static async Task<(long Report, long Item)> ReportedAsync(ReversalScreensWorld world)
    {
        var item = Assert.Single(await world.MaterialAsync("comment", (Text, null)));
        var clearance = long.Parse(await world.ScalarAsync($"SELECT max(id)::text FROM content.item_cleared WHERE item_id = {item}"), CultureInfo.InvariantCulture);
        var outcome = await world.Host.Services.GetRequiredService<PersonalDataReports>().RecordAsync(
            new ReportRequest(ReversalScreensWorld.Annotator, SubmissionWorld.Domain, [new AnnotationSupport(item, 1, 4, 4 + Span.Length, clearance)], ReportMotive.Place), Token);
        Assert.Equal(ReportOutcome.Recorded, outcome);
        return (long.Parse(await world.ScalarAsync("SELECT max(id)::text FROM content.personal_data_report"), CultureInfo.InvariantCulture), item);
    }

    // The frame repeats the address asked, so what is compared is what the page says in its place.
    private static string HeadingOf(Reply reply) => reply.Page.Split("<h1")[1].Split("</main>")[0];
}
