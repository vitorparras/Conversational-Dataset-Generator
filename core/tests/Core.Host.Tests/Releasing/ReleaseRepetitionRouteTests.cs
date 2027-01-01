using System.Globalization;
using System.Net;
using AngleSharp.Html.Parser;
using Core.Boundary.Http;
using Core.Host.Endpoints;
using Core.Host.Releasing;
using Core.Host.Screens;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Tests.Fixtures;
using static Core.Host.Tests.Releasing.ExportDecisionRoutes;

namespace Core.Host.Tests.Releasing;

/// <summary>Asking for an export and sending it to be produced behind the real gate, each once a minute for a session.</summary>
[Trait("Category", "Database")]
public sealed class ReleaseRepetitionRouteTests
{
    private const string Requests = "SELECT count(*)::text FROM content.export_request";
    private const string Runs = "SELECT count(*)::text FROM content.export_run";

    [DatabaseFact]
    public async Task SecondRequestWithinTheWindowIsRefused()
    {
        await using var world = await ReleaseWorld.StartAsync();
        var curator = world.Inner.Curator;
        var session = world.Enter(curator);
        var form = await ExportRouteTests.FormAsync(world);

        var mistyped = await world.AnswerAsync(HttpMethod.Post, ScreenPaths.ReleaseNew, curator, await ExportRouteTests.FormAsync(world, recipient: ""), session);
        var first = await world.AnswerAsync(HttpMethod.Post, ScreenPaths.ReleaseNew, curator, form, session);
        var second = await world.AnswerAsync(HttpMethod.Post, ScreenPaths.ReleaseNew, curator, form, session);
        var keptWithin = await world.Inner.ScalarAsync(Requests);
        var other = await world.AnswerAsync(HttpMethod.Post, ScreenPaths.ReleaseNew, curator, form);

        ReleaseWorld.AssertStatus(HttpStatusCode.OK, mistyped);
        ReleaseWorld.AssertStatus(HttpStatusCode.SeeOther, first);
        ReleaseWorld.AssertStatus(HttpStatusCode.OK, second);
        ReleaseWorld.AssertStatus(HttpStatusCode.SeeOther, other);
        Assert.Equal(("1", "2"), (keptWithin, await world.Inner.ScalarAsync(Requests)));
        Assert.Contains("Você pediu uma exportação", second.Page, StringComparison.Ordinal);
        var page = new HtmlParser().ParseDocument(second.Page);
        Assert.Equal(
            (ReleaseCase.Recipient, ReleaseCase.Contract),
            (page.GetElementById(ReleaseAsked.RecipientField)!.GetAttribute("value"), page.GetElementById(ReleaseAsked.ContractField)!.GetAttribute("value")));
    }

    [DatabaseFact]
    public async Task SecondProductionWithinTheWindowIsRefused()
    {
        await using var world = await ProductionWorld.ApprovedAsync();
        world.Answer = new SealDeliveryResult(SealDeliveryFailure.DestinationAnswered, 500);
        var (release, curator) = (world.Release, world.Release.Inner.Curator);
        var session = release.Enter(curator);
        var sending = ScreenPaths.ReleaseOf(ScreenPaths.ReleaseProduce, world.Request);
        var production = ScreenPaths.ReleaseOf(ScreenPaths.ReleaseProduction, world.Request);

        var first = await release.AnswerAsync(HttpMethod.Post, sending, curator, [], session);
        var whileOpen = await release.AnswerAsync(HttpMethod.Post, sending, curator, [], session);
        _ = await world.MakeAsync(progress: release.Progress);
        var second = await release.AnswerAsync(HttpMethod.Post, sending, curator, [], session);
        var keptWithin = await release.Inner.ScalarAsync(Runs);
        var shown = await release.AnswerAsync(HttpMethod.Get, second.Location!, curator, session: session);
        var another = await release.AnswerAsync(HttpMethod.Post, ScreenPaths.ReleaseOf(ScreenPaths.ReleaseProduce, world.Request + 1), curator, [], session);
        var other = await release.AnswerAsync(HttpMethod.Post, sending, curator, []);

        Assert.Equal((production, production, production), (first.Location, whileOpen.Location, other.Location));
        ReleaseWorld.AssertStatus(HttpStatusCode.NotFound, another);
        Assert.StartsWith($"{production}?{RepetitionNotice.Key}=", second.Location, StringComparison.Ordinal);
        Assert.Equal(("1", "2"), (keptWithin, await release.Inner.ScalarAsync(Runs)));
        Assert.Contains("Você mandou produzir", shown.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task SendingARequestThatIsNotOfThePersonTakesNoWindowAndAnswersAsOneThatIsNotThere()
    {
        await using var world = await ProductionWorld.ApprovedAsync();
        var release = world.Release;
        var own = ScreenPaths.ReleaseOf(ScreenPaths.ReleaseProduce, world.Request);
        var unknown = ScreenPaths.ReleaseOf(ScreenPaths.ReleaseProduce, world.Request + 1);
        var (second, curator) = (release.Enter(release.Inner.Second), release.Enter(release.Inner.Curator));

        var ofAnother = await release.AnswerAsync(HttpMethod.Post, own, release.Inner.Second, [], second);
        var ofNobody = await release.AnswerAsync(HttpMethod.Post, unknown, release.Inner.Second, [], second);
        var mistaken = await release.AnswerAsync(HttpMethod.Post, unknown, release.Inner.Curator, [], curator);
        var keptBefore = await release.Inner.ScalarAsync(Runs);
        var sent = await release.AnswerAsync(HttpMethod.Post, own, release.Inner.Curator, [], curator);

        Assert.All([ofAnother, ofNobody, mistaken], answer => ReleaseWorld.AssertStatus(HttpStatusCode.NotFound, answer));
        Assert.Equal((MainOf(ofNobody.Page), ofNobody.Location), (MainOf(ofAnother.Page), ofAnother.Location));
        Assert.Equal(ScreenPaths.ReleaseOf(ScreenPaths.ReleaseProduction, world.Request), sent.Location);
        Assert.Equal(("0", "1"), (keptBefore, await release.Inner.ScalarAsync(Runs)));
    }

    [DatabaseFact]
    public async Task RequestThenProductionIsNotRefused()
    {
        await using var world = await ReleaseWorld.StartAsync();
        var curator = world.Inner.Curator;
        var session = world.Enter(curator);

        var asked = await world.AnswerAsync(HttpMethod.Post, ScreenPaths.ReleaseNew, curator, await ExportRouteTests.FormAsync(world), session);
        var request = long.Parse(await world.Inner.ScalarAsync("SELECT max(id)::text FROM content.export_request"), CultureInfo.InvariantCulture);
        await CloseAsync(world, request, new ExportCheck(ExportCheckOutcome.Clear));
        ReleaseWorld.AssertStatus(HttpStatusCode.SeeOther, await SendAsync(world, ApproveOf(request), world.Inner.Second));
        var sent = await world.AnswerAsync(HttpMethod.Post, ScreenPaths.ReleaseOf(ScreenPaths.ReleaseProduce, request), curator, [], session);

        ReleaseWorld.AssertStatus(HttpStatusCode.SeeOther, asked);
        Assert.Equal(ScreenPaths.ReleaseOf(ScreenPaths.ReleaseProduction, request), sent.Location);
        Assert.Equal("1", await world.Inner.ScalarAsync(Runs));
    }

    private static string MainOf(string page) => new HtmlParser().ParseDocument(page).QuerySelector("main")!.InnerHtml;
}
