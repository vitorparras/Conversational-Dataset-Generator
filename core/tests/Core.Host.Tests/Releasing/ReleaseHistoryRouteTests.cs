using System.Globalization;
using System.Net;
using AngleSharp.Html.Parser;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Submissions;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using static Core.Host.Tests.Releasing.ExportDecisionRoutes;

namespace Core.Host.Tests.Releasing;

/// <summary>The history of an export behind the real gate: what the chain keeps of it, together, and who receives it only after the reading was recorded.</summary>
[Trait("Category", "Database")]
public sealed class ReleaseHistoryRouteTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task DetailShowsTheThreeEventsTogether()
    {
        await using var world = await ReleaseListRouteTests.DeliveredAsync();
        var inner = world.Release.Inner;
        var (asker, approver) = (await NameOfAsync(inner, inner.Curator), await NameOfAsync(inner, inner.Second));
        var opened = int.Parse(await inner.ScalarAsync(Opened), CultureInfo.InvariantCulture);

        var answer = await world.Release.AnswerAsync(HttpMethod.Get, HistoryOf(world.Request), inner.Curator);

        ReleaseWorld.AssertStatus(HttpStatusCode.OK, answer);
        var page = await new HtmlParser().ParseDocumentAsync(answer.Page, Token);
        Assert.Equal(
            [("Pediu", asker), ("Aprovou", approver), ("Produção pronta", "Sistema"), ("Retirou o arquivo", asker)],
            ScreenPattern.RowsOf(page).Select(row => (row[0], row[1])));
        Assert.All(
            [ReleaseCase.Recipient, ReleaseCase.Contract, ReleaseCase.Mark, await inner.ScalarAsync("SELECT content_digest FROM content.export_run")],
            told => Assert.Contains(told, answer.Page, StringComparison.Ordinal));
        Assert.Equal((opened + 1).ToString(CultureInfo.InvariantCulture), await inner.ScalarAsync(Opened));
        ReleaseWorld.AssertStatus(HttpStatusCode.OK, await world.Release.AnswerAsync(HttpMethod.Get, HistoryOf(world.Request), inner.Curator));
        Assert.Equal((opened + 2).ToString(CultureInfo.InvariantCulture), await inner.ScalarAsync(Opened));
        AssertUntold(world.Release);
    }

    [DatabaseFact]
    public async Task ReleaseOfAFindingIsToldBetweenTheTwoProductions()
    {
        await using var world = await ProductionWorld.SentAsync("zqx 000.000.000-01");
        var inner = world.Release.Inner;
        _ = await world.MakeAsync();
        await world.ReleaseEveryFindingAsync();
        _ = await world.SendAgainAsync();
        _ = await world.MakeAsync();

        var answer = await world.Release.AnswerAsync(HttpMethod.Get, HistoryOf(world.Request), inner.Curator);

        ReleaseWorld.AssertStatus(HttpStatusCode.OK, answer);
        Assert.Equal(
            [("Produção parada", "Sistema"), ("Liberou um trecho", await NameOfAsync(inner, inner.Second)), ("Produção pronta", "Sistema")],
            ScreenPattern.RowsOf(await new HtmlParser().ParseDocumentAsync(answer.Page, Token)).Skip(2).Select(row => (row[0], row[1])));
        Assert.DoesNotContain("000.000", answer.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task ReadingThatIsNotRecordedOpensNoReceiver()
    {
        await using var world = await ReleaseWorld.StartAsync();
        var request = await AskedAsync(world);
        await world.Inner.LoseEveryLinkAsync("export_request_read");

        var answer = await world.AnswerAsync(HttpMethod.Get, HistoryOf(request), world.Inner.Curator);

        ReleaseWorld.AssertStatus(HttpStatusCode.ServiceUnavailable, answer);
        AssertUntold(world, answer.Page);
        Assert.Equal("Pediu", Assert.Single(ScreenPattern.RowsOf(await new HtmlParser().ParseDocumentAsync(answer.Page, Token)))[0]);
    }

    // The key is read after the history was found and before who receives it is opened, which is when the function is taken.
    [DatabaseFact]
    public async Task FunctionTakenBetweenTheTwoReadingsOpensNoReceiver()
    {
        await using var world = await ReleaseWorld.StartAsync();
        var request = await AskedAsync(world);
        world.Key.BeforeNextReading = () => SeededGrants.RevokeAsync(world.Inner.Submissions.Database, world.Inner.Curator, SubmissionWorld.NameOf(SubmissionWorld.Domain));

        var answer = await world.AnswerAsync(HttpMethod.Get, HistoryOf(request), world.Inner.Curator);

        Assert.Null(world.Key.BeforeNextReading);
        ReleaseWorld.AssertStatus(HttpStatusCode.NotFound, answer);
        Assert.Equal("0", await world.Inner.ScalarAsync(Opened));
        AssertUntold(world, answer.Page);
    }

    [DatabaseFact]
    public async Task HistoryIsReadWhileTheDecisionAboutATamperingWaits()
    {
        await using var world = await ReleaseWorld.StartAsync();
        var request = await AskedAsync(world);
        await world.Inner.Submissions.Database.RunAsOwnerAsync("INSERT INTO public.person (name, function_name) VALUES ('zqx-administracao', 'Administração técnica')");
        var administrator = long.Parse(await world.Inner.ScalarAsync("SELECT id::text FROM public.person WHERE name = 'zqx-administracao'"), CultureInfo.InvariantCulture);
        ReleaseWorld.AssertStatus(HttpStatusCode.SeeOther, await world.AnswerAsync(
            HttpMethod.Post, ScreenPaths.Tampering, administrator, new Dictionary<string, string> { [TamperingScreen.ProtocolField] = "ZQX-LAUDO/1", [TamperingScreen.SeenField] = "" }));

        var answer = await world.AnswerAsync(HttpMethod.Get, HistoryOf(request), world.Inner.Curator);

        ReleaseWorld.AssertStatus(HttpStatusCode.OK, answer);
        Assert.Contains(ReleaseCase.Recipient, answer.Page, StringComparison.Ordinal);
        Assert.Equal("1", await world.Inner.ScalarAsync(Opened));
    }

    [DatabaseFact]
    public async Task RequestOfAnotherDomainAnswersAsOneThatDoesNotExist()
    {
        await using var world = await ReleaseWorld.StartAsync();
        var request = await AskedAsync(world);
        var elsewhere = await ReleaseWorld.PersonAsync(world.Inner, "zqx-curadora-de-fora", PersonFunctions.Curation, SubmissionWorld.OtherDomain);

        var there = await world.AnswerAsync(HttpMethod.Get, HistoryOf(request), elsewhere);
        var none = await world.AnswerAsync(HttpMethod.Get, HistoryOf(request + 1000), elsewhere);

        ReleaseWorld.AssertStatus(HttpStatusCode.NotFound, there);
        Assert.Equal((none.Status, none.Page), (there.Status, there.Page));
        Assert.Equal("0", await world.Inner.ScalarAsync(Opened));
    }

    private static string HistoryOf(long request) => ScreenPaths.ReleaseOf(ScreenPaths.ReleaseHistory, request);

    private static Task<string> NameOfAsync(ReversalScreensWorld world, long person) => world.ScalarAsync($"SELECT name FROM public.person WHERE id = {person}");
}
