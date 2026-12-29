using System.Globalization;
using System.Net;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content;
using Core.Persistence.Content.Reporting;
using Core.Persistence.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;

namespace Core.Host.Tests;

/// <summary>Who made a report and curates the domain since then is told that someone else of the curation decides it, on every page of the decision, and nothing is read nor written.</summary>
[Trait("Category", "Database")]
public sealed class OwnReportRouteTests
{
    private const string Text = "zqxsigilo. zqxsegredo.";
    private const string States = "SELECT string_agg(state, ',' ORDER BY id) FROM content.personal_data_report";
    private const string Readings = "SELECT count(*)::text FROM public.custody_event WHERE step = 'pseudonymized_text_read' AND actor_person_id IS NOT NULL";

    private static readonly Dictionary<string, string> Unread = new(StringComparer.Ordinal) { [ItemScreen.SeenKey] = "0" };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task OwnReportIsNeitherConfirmedNorRejected()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var report = Assert.Single(await ReportedAsync(world, (0, 10)));
        var confirming = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [ReportConfirmationScreen.ReportsKey] = $"{report}",
            [ReportConfirmationScreen.MarkerKeyOf(1)] = "pessoa"
        };

        Reply[] answers =
        [
            await world.GetAsync(ScreenPaths.ReportRejectionOf(report), ReversalScreensWorld.Annotator),
            await world.PostAsync(ScreenPaths.ReportRejectionOf(report), new Dictionary<string, string>(), ReversalScreensWorld.Annotator),
            await world.PostAsync(ScreenPaths.ReportConfirmationOf(report), Unread, ReversalScreensWorld.Annotator),
            await world.PostAsync(ScreenPaths.ReportConfirmationOf(report), confirming, ReversalScreensWorld.Annotator)
        ];

        Assert.All(answers, answer =>
        {
            Assert.Equal(HttpStatusCode.Conflict, answer.Status);
            Assert.Contains(ReportScreen.OwnNote, answer.Page, StringComparison.Ordinal);
            Assert.DoesNotContain("zqxsigilo", answer.Page, StringComparison.Ordinal);
        });
        Assert.Equal(("open", "0"), (await world.ScalarAsync(States), await world.ScalarAsync(Readings)));
    }

    [DatabaseFact]
    public async Task ReportOfAnotherIsNotConfirmedWhileOneOfTheItemIsOwn()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var reports = await ReportedAsync(world, (0, 10), (11, 22));

        // The second as if someone else had made it.
        await world.Submissions.Database.ExecuteAsSuperuserAsync(
            $"ALTER TABLE content.personal_data_report DISABLE TRIGGER USER; UPDATE content.personal_data_report SET reported_by = {world.Second} WHERE id = {reports[1]}");

        var opened = await world.PostAsync(ScreenPaths.ReportConfirmationOf(reports[1]), Unread, ReversalScreensWorld.Annotator);

        Assert.Equal(HttpStatusCode.Conflict, opened.Status);
        Assert.Contains(ReportConfirmationScreen.OwnReportNote, opened.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqxsegredo", opened.Page, StringComparison.Ordinal);
        Assert.Equal(("open,open", "0"), (await world.ScalarAsync(States), await world.ScalarAsync(Readings)));
    }

    /// <summary>A report of each span of one item by who annotates it, who curates the domain from then on.</summary>
    private static async Task<long[]> ReportedAsync(ReversalScreensWorld world, params (int Start, int End)[] spans)
    {
        var item = Assert.Single(await world.MaterialAsync("comment", (Text, null)));
        var clearance = Number(await world.ScalarAsync($"SELECT max(id)::text FROM content.item_cleared WHERE item_id = {item}"));
        var marked = spans.Select((span, at) => new AnnotationSupport(item, at + 1, span.Start, span.End, clearance)).ToList();
        var outcome = await world.Host.Services.GetRequiredService<PersonalDataReports>().RecordAsync(
            new ReportRequest(ReversalScreensWorld.Annotator, SubmissionWorld.Domain, marked, ReportMotive.Name), Token);
        Assert.Equal(ReportOutcome.Recorded, outcome);
        await world.Submissions.Database.RunAsOwnerAsync(
            [$"UPDATE public.person SET function_name = 'Curadoria do acervo' WHERE id = {ReversalScreensWorld.Annotator}", .. SeededGrants.FollowingTheRegistry]);
        return [.. (await world.ScalarAsync("SELECT string_agg(id::text, ',' ORDER BY id) FROM content.personal_data_report")).Split(',').Select(Number)];
    }

    private static long Number(string text) => long.Parse(text, CultureInfo.InvariantCulture);
}
