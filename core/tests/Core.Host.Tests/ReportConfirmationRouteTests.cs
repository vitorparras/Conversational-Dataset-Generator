using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content;
using Core.Persistence.Content.Reporting;
using Core.Persistence.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using static Core.Host.Screens.ReportConfirmationScreen;

namespace Core.Host.Tests;

/// <summary>
/// The confirmation of a report of personal data behind the real gates: asked on a page of its own with every open report of the item, recorded once, refused with the list of now when
/// something came between, and never with the span in the address, in the list nor in the log.
/// </summary>
[Trait("Category", "Database")]
public sealed class ReportConfirmationRouteTests
{
    // The emoji is one code point and two UTF-16 units, so the span replaced is the one reported only when both are counted the same way.
    private const string Text = "😀 zqxsigilo. zqxsegredo.";

    private const string Decisions = "SELECT coalesce(string_agg(concat_ws('|', id, state, decided_by), ',' ORDER BY id), '') FROM content.personal_data_report";

    private const string Readings = "SELECT count(*)::text FROM public.custody_event WHERE step = 'pseudonymized_text_read' AND actor_person_id IS NOT NULL";

    private static readonly (int Start, int End) One = (2, 12);
    private static readonly (int Start, int End) Two = (13, 24);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task ConfirmationAsksOnItsOwnPage()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var item = await ItemAsync(world);
        var report = await ReportedAsync(world, item, One);

        var address = await world.GetAsync(ScreenPaths.ReportConfirmationOf(report));
        var unread = await world.ScalarAsync(Readings);
        var asked = await world.PostAsync(ScreenPaths.ReportConfirmationOf(report), Seen(0));
        var repeated = await world.PostAsync(ScreenPaths.ReportConfirmationOf(report), Seen(0));
        var decided = await world.PostAsync(ScreenPaths.ReportConfirmationOf(report), Deciding($"{report}", "lugar"));
        var back = await world.GetAsync(decided.Location!);
        var opened = await world.PostAsync(ScreenPaths.ReportOf(report), Seen(1));

        Assert.Equal((HttpStatusCode.OK, "0"), (address.Status, unread));
        Assert.DoesNotContain("zqxsigilo", address.Page, StringComparison.Ordinal);
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.Conflict), (asked.Status, repeated.Status));
        Assert.Contains("<mark>zqxsigilo.</mark>", asked.Page, StringComparison.Ordinal);
        Assert.Equal((HttpStatusCode.SeeOther, $"{ScreenPaths.Reports}?{ReportsScreen.ConfirmedMark}"), (decided.Status, decided.Location));
        Assert.Contains(ReportsScreen.ConfirmedNote, back.Page, StringComparison.Ordinal);
        Assert.Equal($"{report}|confirmed|{world.Curator}", await world.ScalarAsync(Decisions));
        Assert.Matches("LUGAR_[0-9]{8} zqxsegredo[.]", opened.Page);
        Assert.DoesNotContain("zqxsigilo", opened.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task WhatLeavesTheTextIsWhatThePageShowedOfTheAddressTheSpansTouch()
    {
        const string text = "😀 fala zqx@exemplo_zqx.invalid hoje";
        await using var world = await ReversalScreensWorld.StartAsync();
        var item = await ItemAsync(world, text);
        var first = await ReportedAsync(world, item, (7, 10));
        var second = await ReportedAsync(world, item, (11, 18));

        var asked = await world.PostAsync(ScreenPaths.ReportConfirmationOf(first), Seen(0));
        _ = await world.PostAsync(ScreenPaths.ReportConfirmationOf(first), Deciding($"{first};{second}", "pessoa", "lugar"));
        var opened = await world.PostAsync(ScreenPaths.ReportOf(first), Seen(1));

        var shown = Regex.Matches(asked.Page, "<mark>(.*?)</mark>").Select(mark => mark.Groups[1].Value).ToList();
        Assert.Equal(["zqx@exemplo_zqx.invalid", "zqx@exemplo_zqx.invalid"], shown);
        Assert.Matches(text[2..].Replace(shown[0], "PESSOA_[0-9]{8}", StringComparison.Ordinal), opened.Page);
        Assert.DoesNotContain("exemplo_zqx", opened.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("LUGAR_", opened.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task SecondDecisionIsAnsweredThatItWasDecided()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var report = await ReportedAsync(world, await ItemAsync(world), One);
        _ = await world.PostAsync(ScreenPaths.ReportConfirmationOf(report), Deciding($"{report}", "pessoa"));

        var again = await world.PostAsync(ScreenPaths.ReportConfirmationOf(report), Deciding($"{report}", "lugar"), world.Second);

        Assert.Equal(HttpStatusCode.Conflict, again.Status);
        Assert.Contains(ReportScreen.DecidedNote, again.Page, StringComparison.Ordinal);
        Assert.Equal($"{report}|confirmed|{world.Curator}", await world.ScalarAsync(Decisions));
    }

    [DatabaseFact]
    public async Task ReportThatCameMeanwhileRefusesAndComesInTheListOfNow()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var item = await ItemAsync(world);
        var first = await ReportedAsync(world, item, One);
        _ = await world.PostAsync(ScreenPaths.ReportConfirmationOf(first), Seen(0));
        var second = await ReportedAsync(world, item, Two);

        var refused = await world.PostAsync(ScreenPaths.ReportConfirmationOf(first), Deciding($"{first}", "pessoa"));
        var left = await world.ScalarAsync(Decisions);
        var decided = await world.PostAsync(ScreenPaths.ReportConfirmationOf(first), Deciding($"{first};{second}", "pessoa", RejectedChoice));

        Assert.Equal(HttpStatusCode.Conflict, refused.Status);
        Assert.Contains(ChangedNote, refused.Page, StringComparison.Ordinal);
        Assert.Contains("<mark>zqxsegredo.</mark>", refused.Page, StringComparison.Ordinal);
        Assert.Equal($"{first}|open,{second}|open", left);
        Assert.Equal(HttpStatusCode.SeeOther, decided.Status);
        Assert.Equal($"{first}|confirmed|{world.Curator},{second}|rejected|{world.Curator}", await world.ScalarAsync(Decisions));
    }

    [DatabaseFact]
    public async Task TextChangedSinceTheReportIsSaidAndNothingIsAsked()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var item = await ItemAsync(world);
        var report = await ReportedAsync(world, item, One);

        // What a rerun does to the clearance, which it writes again with the new text.
        await world.Submissions.Database.ExecuteAsSuperuserAsync($"DELETE FROM content.item_cleared WHERE item_id = {item}");

        var asked = await world.PostAsync(ScreenPaths.ReportConfirmationOf(report), Seen(0));
        var refused = await world.PostAsync(ScreenPaths.ReportConfirmationOf(report), Deciding($"{report}", "pessoa"));

        Assert.Equal((HttpStatusCode.Conflict, HttpStatusCode.Conflict), (asked.Status, refused.Status));
        Assert.Contains(ReportScreen.ChangedNote, refused.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqxsigilo", asked.Page + refused.Page, StringComparison.Ordinal);
        Assert.Equal(($"{report}|open", "0"), (await world.ScalarAsync(Decisions), await world.ScalarAsync(Readings)));
    }

    [DatabaseFact]
    public async Task SpanWithNoChoiceIsAskedAgainAndNothingIsRecorded()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var item = await ItemAsync(world);
        var first = await ReportedAsync(world, item, One);
        var second = await ReportedAsync(world, item, Two);

        var missing = await world.PostAsync(ScreenPaths.ReportConfirmationOf(first), Deciding($"{first};{second}", "lugar", ""));
        var unknown = await world.PostAsync(ScreenPaths.ReportConfirmationOf(first), Deciding($"{first};{second}", "lugar", "zqx"));

        Assert.All(new[] { missing, unknown }, reply => Assert.Contains(UnchosenNote, reply.Page, StringComparison.Ordinal));
        Assert.Equal($"{first}|open,{second}|open", await world.ScalarAsync(Decisions));
    }

    [DatabaseFact]
    public async Task ConfirmedCasesAreCountedByMotiveWithoutTheSpan()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var item = await ItemAsync(world);
        var first = await ReportedAsync(world, item, One);
        var second = await ReportedAsync(world, item, Two, ReportMotive.Name);
        _ = await world.PostAsync(ScreenPaths.ReportConfirmationOf(first), Deciding($"{first};{second}", "pessoa", "lugar"));
        var rejected = await ReportedAsync(world, await ItemAsync(world), One);
        _ = await world.PostAsync(ScreenPaths.ReportRejectionOf(rejected), new Dictionary<string, string>());

        var confirmed = await world.GetAsync($"{ScreenPaths.Reports}?{ReportsScreen.StateKey}=confirmado");
        var open = await world.GetAsync(ScreenPaths.Reports);

        var table = confirmed.Page.Split("id=\"relatos-motivos-tabela")[1].Split("</table>")[0];
        Assert.Matches("Nome ou apelido</th>\\s*<td[^>]*>1</td>", table);
        Assert.Matches("Lugar descrito</th>\\s*<td[^>]*>1</td>", table);
        Assert.DoesNotContain(ReportsScreen.MotivesCaption, open.Page, StringComparison.Ordinal);
        Assert.DoesNotMatch("zqxsigilo|zqxsegredo", confirmed.Page);
    }

    [DatabaseFact]
    public async Task WithoutTheKeyTheConfirmationIsUnavailable()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var report = await ReportedAsync(world, await ItemAsync(world), One);
        world.LoseTheKey();

        var asked = await world.PostAsync(ScreenPaths.ReportConfirmationOf(report), Seen(0));
        var decided = await world.PostAsync(ScreenPaths.ReportConfirmationOf(report), Deciding($"{report}", "pessoa"));

        Assert.Equal((HttpStatusCode.ServiceUnavailable, HttpStatusCode.ServiceUnavailable), (asked.Status, decided.Status));
        Assert.Equal(($"{report}|open", "0"), (await world.ScalarAsync(Decisions), await world.ScalarAsync(Readings)));
    }

    [DatabaseFact]
    public async Task WhoLeavesTheCurationAfterTheGateIsForbidden()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var report = await ReportedAsync(world, await ItemAsync(world), One);
        world.BeforeTheNextKey(() => world.Submissions.Database.RunAsOwnerAsync(
            $"UPDATE public.domain_grant SET revoked_at = now() WHERE person_id = {world.Curator} AND domain_id = {SubmissionWorld.Domain}"));

        var refused = await world.PostAsync(ScreenPaths.ReportConfirmationOf(report), Deciding($"{report}", "pessoa"));

        Assert.Equal(HttpStatusCode.Forbidden, refused.Status);
        Assert.Contains(NotCurationNote, refused.Page, StringComparison.Ordinal);
        Assert.Equal($"{report}|open", await world.ScalarAsync(Decisions));
    }

    [DatabaseFact]
    public async Task ConfirmationTheChainDoesNotTakeLeavesTheReportOpen()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var report = await ReportedAsync(world, await ItemAsync(world), One);
        await world.RefuseInTheChainAsync("report_confirmed");

        var refused = await world.PostAsync(ScreenPaths.ReportConfirmationOf(report), Deciding($"{report}", "pessoa"));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.Status);
        Assert.Contains(NotRecordedNote, refused.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqxsigilo", refused.Page, StringComparison.Ordinal);
        Assert.Equal($"{report}|open", await world.ScalarAsync(Decisions));
    }

    [DatabaseFact]
    public async Task OnlyCurationOfTheDomainReachesTheConfirmation()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var report = await ReportedAsync(world, await ItemAsync(world), One);

        var annotating = await world.PostAsync(ScreenPaths.ReportConfirmationOf(report), Deciding($"{report}", "pessoa"), ReversalScreensWorld.Annotator);
        var ofAnother = await world.PostAsync(ScreenPaths.ReportConfirmationOf(report), Seen(0), world.Other);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (annotating.Status, ofAnother.Status));
        Assert.Equal(($"{report}|open", "0"), (await world.ScalarAsync(Decisions), await world.ScalarAsync(Readings)));
    }

    private static Dictionary<string, string> Seen(int readings) => new(StringComparer.Ordinal) { [ItemScreen.SeenKey] = readings.ToString(CultureInfo.InvariantCulture) };

    private static Dictionary<string, string> Deciding(string reports, params string[] choices) =>
        new(choices.Select((choice, at) => KeyValuePair.Create(MarkerKeyOf(at + 1), choice)), StringComparer.Ordinal) { [ReportsKey] = reports };

    private static async Task<long> ItemAsync(ReversalScreensWorld world, string text = Text) => Assert.Single(await world.MaterialAsync("comment", (text, null)));

    /// <summary>A report of the span of the item by who annotates it.</summary>
    private static async Task<long> ReportedAsync(ReversalScreensWorld world, long item, (int Start, int End) span, ReportMotive motive = ReportMotive.Place)
    {
        var clearance = long.Parse(await world.ScalarAsync($"SELECT max(id)::text FROM content.item_cleared WHERE item_id = {item}"), CultureInfo.InvariantCulture);
        var outcome = await world.Host.Services.GetRequiredService<PersonalDataReports>().RecordAsync(
            new ReportRequest(ReversalScreensWorld.Annotator, SubmissionWorld.Domain, [new AnnotationSupport(item, 1, span.Start, span.End, clearance)], motive), Token);
        Assert.Equal(ReportOutcome.Recorded, outcome);
        return long.Parse(await world.ScalarAsync("SELECT max(id)::text FROM content.personal_data_report"), CultureInfo.InvariantCulture);
    }
}
