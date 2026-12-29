using System.Globalization;
using System.Net;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content.Exporting;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Releasing;

/// <summary>The record of a tampering and the decision of the domain behind the real gate: who reaches each page, what stops the export while the decision waits and what goes on after it.</summary>
[Trait("Category", "Database")]
public sealed class TamperingRouteTests
{
    private const string Report = "ZQX-LAUDO/1";
    private const string Decision = "ZQX-DECISAO/1";

    [DatabaseFact]
    public async Task ProductionWaitsForTheDecisionThatItsPageLeadsToAndGoesOnAlone()
    {
        await using var world = await ProductionWorld.SentAsync();
        var curator = world.Release.Inner.Curator;
        var administrator = await AdministratorAsync(world.Release);

        var recorded = await SendAsync(world.Release, ScreenPaths.Tampering, administrator, Report);
        var waited = await world.MakeAsync(progress: world.Release.Progress);
        var held = await world.StatesAsync();
        var production = await ReadAsync(world.Release, ScreenPaths.ReleaseOf(ScreenPaths.ReleaseProduction, world.Request), curator);
        var asking = await ReadAsync(world.Release, ScreenPaths.TamperingDecision, curator);
        var decided = await SendAsync(world.Release, ScreenPaths.TamperingDecision, curator, Decision, SeenIn(asking));
        var made = await world.MakeAsync(progress: world.Release.Progress);

        ReleaseWorld.AssertStatus(HttpStatusCode.SeeOther, recorded);
        Assert.Equal((false, "queued"), (waited, held));
        Assert.NotNull(production.QuerySelector($"[role=alert] a[href='{ScreenPaths.TamperingDecision}']"));
        Assert.DoesNotContain("a cadeia não confere", production.Body!.TextContent, StringComparison.Ordinal);
        Assert.Contains(Report, asking.QuerySelector("dl")!.TextContent, StringComparison.Ordinal);
        ReleaseWorld.AssertStatus(HttpStatusCode.SeeOther, decided);
        Assert.Equal((true, "ready:made"), (made, await world.StatesAsync()));
    }

    [DatabaseFact]
    public async Task ExportIsNotSentWhileTheDecisionWaits()
    {
        await using var world = await ProductionWorld.ApprovedAsync();
        var curator = world.Release.Inner.Curator;
        _ = await SendAsync(world.Release, ScreenPaths.Tampering, await AdministratorAsync(world.Release), Report);

        var page = await ReadAsync(world.Release, ScreenPaths.ReleaseOf(ScreenPaths.ReleaseProduction, world.Request), curator);
        var sent = await world.Release.AnswerAsync(HttpMethod.Post, ScreenPaths.ReleaseOf(ScreenPaths.ReleaseProduce, world.Request), curator, []);

        Assert.Null(page.QuerySelector("#produzir"));
        Assert.Equal((HttpStatusCode.ServiceUnavailable, "none"), (sent.Status, await world.StatesAsync()));
        Assert.Contains(ScreenPaths.TamperingDecision, sent.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("a cadeia não confere", sent.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task PagesOfTheRequestAndOfTheApprovalSayTheDecisionWaits()
    {
        await using var release = await ReleaseWorld.StartAsync();
        var (request, second) = (await ExportDecisionRoutes.AskedAsync(release), release.Inner.Second);
        string[] pages = [ExportDecisionRoutes.PageOf(request), ExportDecisionRoutes.ApproveOf(request), ExportDecisionRoutes.RefuseOf(request)];
        var before = await release.AnswerAsync(HttpMethod.Get, pages[0], second);

        _ = await SendAsync(release, ScreenPaths.Tampering, await AdministratorAsync(release), Report);

        Assert.DoesNotContain(ScreenPaths.TamperingDecision, before.Page, StringComparison.Ordinal);
        foreach (var page in pages)
        {
            Assert.NotNull((await ReadAsync(release, page, second)).QuerySelector($"[role=alert] a[href='{ScreenPaths.TamperingDecision}']"));
        }
    }

    [DatabaseFact]
    public async Task FileIsNotTakenWhileTheDecisionWaits()
    {
        await using var world = await ProductionWorld.MadeAsync();
        var (release, curator) = (world.Release, world.Release.Inner.Curator);
        _ = await SendAsync(release, ScreenPaths.Tampering, await AdministratorAsync(release), Report);

        var page = await ReadAsync(release, ScreenPaths.ReleaseOf(ScreenPaths.ReleaseDelivery, world.Request), curator);
        var taken = await release.TakeAsync(world.Request, curator);

        Assert.NotNull(page.QuerySelector($"[role=alert] a[href='{ScreenPaths.TamperingDecision}']"));
        Assert.Null(page.QuerySelector("#retirar"));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, taken.Status);
        Assert.Equal("0", await release.Inner.ScalarAsync("SELECT count(*)::text FROM content.export_delivery"));
    }

    [DatabaseFact]
    public async Task StretchReleasedWhileTheDecisionWaitsLetsNothingBeProducedUntilIt()
    {
        await using var world = await ProductionWorld.SentAsync("zqx 000.000.000-01");
        _ = await world.MakeAsync();
        var (release, curator, second) = (world.Release, world.Release.Inner.Curator, world.Release.Inner.Second);
        _ = await SendAsync(release, ScreenPaths.Tampering, await AdministratorAsync(release), Report);
        var finding = ScreenPaths.ReleaseFindingOf(world.Request, long.Parse(await release.Inner.ScalarAsync("SELECT id::text FROM content.export_finding"), CultureInfo.InvariantCulture));

        var listed = await ReadAsync(release, ScreenPaths.ReleaseOf(ScreenPaths.ReleaseProduction, world.Request), second);
        var released = await ExportDecisionRoutes.SendAsync(release, finding, second, nameof(ExportReleaseReason.InventedExample));
        var sent = await release.AnswerAsync(HttpMethod.Post, ScreenPaths.ReleaseOf(ScreenPaths.ReleaseProduce, world.Request), curator, []);
        _ = await world.MakeAsync();
        var held = await world.StatesAsync();
        _ = await SendAsync(release, ScreenPaths.TamperingDecision, curator, Decision, SeenIn(await ReadAsync(release, ScreenPaths.TamperingDecision, curator)));
        _ = await world.SendAgainAsync();
        _ = await world.MakeAsync();

        Assert.NotNull(listed.QuerySelector($"[role=alert] a[href='{ScreenPaths.TamperingDecision}']"));
        Assert.NotNull(listed.QuerySelector($"li a[href='{finding}']"));
        ReleaseWorld.AssertStatus(HttpStatusCode.SeeOther, released);
        Assert.Equal("1", await release.Inner.ScalarAsync("SELECT count(*)::text FROM content.export_finding WHERE released_at IS NOT NULL"));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, sent.Status);
        Assert.Equal("blocked:10", held);
        Assert.Equal("blocked:10,ready:made", await world.StatesAsync());
    }

    [DatabaseFact]
    public async Task WhoRecordedItIsToldThatAnotherPersonDecides()
    {
        await using var release = await ReleaseWorld.StartAsync();
        var administrator = await AdministratorAsync(release);
        _ = await SendAsync(release, ScreenPaths.Tampering, administrator, Report);
        await release.Inner.Submissions.Database.RunAsOwnerAsync($"UPDATE public.person SET function_name = '{PersonFunctions.Curation}' WHERE id = {administrator}");
        await SeededGrants.GrantAsync(
            release.Inner.Submissions.Database, administrator, SubmissionWorld.NameOf(SubmissionWorld.Domain), PersonFunctions.Curation);

        var asking = await ReadAsync(release, ScreenPaths.TamperingDecision, administrator);
        var refused = await SendAsync(release, ScreenPaths.TamperingDecision, administrator, Decision, SeenIn(asking));

        Assert.Equal(HttpStatusCode.OK, refused.Status);
        Assert.Contains("quem registrou a adulteração não decide sobre ela.", refused.Page, StringComparison.Ordinal);
        Assert.Equal("0", await DecisionsAsync(release));
    }

    [DatabaseFact]
    public async Task EachPageAnswersItsOwnFunctionAlone()
    {
        await using var release = await ReleaseWorld.StartAsync();
        var administrator = await AdministratorAsync(release);
        var curator = release.Inner.Curator;

        Reply[] refused =
        [
            await release.AnswerAsync(HttpMethod.Get, ScreenPaths.Tampering, curator),
            await SendAsync(release, ScreenPaths.Tampering, curator, Report),
            await release.AnswerAsync(HttpMethod.Get, ScreenPaths.TamperingDecision, administrator),
            await SendAsync(release, ScreenPaths.TamperingDecision, administrator, Decision, "1")
        ];
        var own = await release.AnswerAsync(HttpMethod.Get, ScreenPaths.Tampering, administrator);

        Assert.All(refused, answer => Assert.Equal(HttpStatusCode.NotFound, answer.Status));
        Assert.Equal(HttpStatusCode.OK, own.Status);
        Assert.Equal("0", await release.Inner.ScalarAsync("SELECT count(*)::text FROM public.custody_event WHERE step LIKE 'tampering%'"));
    }

    [DatabaseFact]
    public async Task ChainThatDoesNotHoldTakesNoRecordAndThePageSaysToRestoreFirst()
    {
        await using var release = await ReleaseWorld.StartAsync();
        var administrator = await AdministratorAsync(release);
        await release.Inner.BreakTheChainAsync();

        var refused = await SendAsync(release, ScreenPaths.Tampering, administrator, Report);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.Status);
        Assert.Contains("restaure antes a cópia boa", refused.Page, StringComparison.Ordinal);
        Assert.Contains(Report, refused.Page, StringComparison.Ordinal);
    }

    private static Task<string> DecisionsAsync(ReleaseWorld release) =>
        release.Inner.ScalarAsync("SELECT count(*)::text FROM public.custody_event WHERE step = 'tampering_decided'");

    private static async Task<long> AdministratorAsync(ReleaseWorld release)
    {
        await release.Inner.Submissions.Database.RunAsOwnerAsync("INSERT INTO public.person (name, function_name) VALUES ('zqx-administracao', 'Administração técnica')");
        return long.Parse(await release.Inner.ScalarAsync("SELECT id::text FROM public.person WHERE name = 'zqx-administracao'"), CultureInfo.InvariantCulture);
    }

    private static async Task<IHtmlDocument> ReadAsync(ReleaseWorld release, string route, long person)
    {
        var answer = await release.AnswerAsync(HttpMethod.Get, route, person);
        ReleaseWorld.AssertStatus(HttpStatusCode.OK, answer);
        return await new HtmlParser().ParseDocumentAsync(answer.Page, TestContext.Current.CancellationToken);
    }

    private static string SeenIn(IHtmlDocument page) => page.QuerySelector($"[name={TamperingScreen.SeenField}]")!.GetAttribute("value")!;

    private static Task<Reply> SendAsync(ReleaseWorld release, string route, long person, string document, string? seen = null) =>
        release.AnswerAsync(HttpMethod.Post, route, person, new Dictionary<string, string> { [TamperingScreen.ProtocolField] = document, [TamperingScreen.SeenField] = seen ?? "" });
}
