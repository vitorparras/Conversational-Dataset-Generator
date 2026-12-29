using System.Net;
using Core.Boundary.Http;
using Core.Host.Endpoints;
using Core.Host.Releasing;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Tests.Fixtures;
using static Core.Host.Tests.Releasing.ExportDecisionRoutes;

namespace Core.Host.Tests.Releasing;

/// <summary>
/// The production of an export behind the real gate and the parts of the root: who asked sends it, whoever curates follows it, and the page says which check stopped it, with nothing of who receives
/// it nor of the material.
/// </summary>
[Trait("Category", "Database")]
public sealed class ReleaseProductionRouteTests
{
    private const string Planted = "zqx 000.000.000-01";

    [DatabaseFact]
    public async Task WhoAskedSendsItAndThePageFollowsItUntilItIsMade()
    {
        await using var world = await ProductionWorld.ApprovedAsync();
        var curator = world.Release.Inner.Curator;

        var before = await PageAsync(world, curator);
        var sent = await SendAsync(world, curator);
        var open = await PageAsync(world, curator);
        var made = await world.MakeAsync(progress: world.Release.Progress);
        var after = await PageAsync(world, curator);

        Assert.Contains("Nada foi produzido ainda.", before.Page, StringComparison.Ordinal);
        Assert.Equal((HttpStatusCode.SeeOther, ProductionOf(world.Request)), (sent.Status, sent.Location));
        Assert.Contains("Conferindo: Cadeia de custódia, 1 de 11.", open.Page, StringComparison.Ordinal);
        Assert.Equal((true, "ready:made"), (made, await world.StatesAsync()));
        Assert.Contains("Todas as conferências passaram.", after.Page, StringComparison.Ordinal);
        Assert.Contains(await world.Release.Inner.ScalarAsync("SELECT content_digest FROM content.export_run"), after.Page, StringComparison.Ordinal);
        AssertUntold(world.Release, before.Page, open.Page, after.Page);
    }

    [DatabaseFact]
    public async Task AnotherPersonFollowsItAndDoesNotSendIt()
    {
        await using var world = await ProductionWorld.ApprovedAsync();
        var second = world.Release.Inner.Second;

        var page = await PageAsync(world, second);
        var sent = await SendAsync(world, second);
        var unknown = await world.Release.AnswerAsync(HttpMethod.Get, ProductionOf(world.Request + 1), second);

        Assert.Contains("Quem fez o pedido manda produzir.", page.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("id=\"produzir\"", page.Page, StringComparison.Ordinal);
        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound, "none"), (sent.Status, unknown.Status, await world.StatesAsync()));
    }

    [DatabaseFact]
    public async Task RequestThatWasNotApprovedLeadsToItsOwnPageAndProducesNothing()
    {
        await using var release = await ReleaseWorld.StartAsync();
        var request = await AskedAsync(release);

        var sent = await release.AnswerAsync(HttpMethod.Post, SendingOf(request), release.Inner.Curator, []);
        var page = await release.AnswerAsync(HttpMethod.Get, ProductionOf(request), release.Inner.Curator);

        Assert.Equal((HttpStatusCode.SeeOther, ProductionOf(request)), (sent.Status, sent.Location));
        Assert.Equal((HttpStatusCode.SeeOther, PageOf(request)), (page.Status, page.Location));
        Assert.Equal("0", await release.Inner.ScalarAsync("SELECT count(*)::text FROM content.export_run"));
    }

    [DatabaseFact]
    public async Task SealThatDidNotArriveIsToldAndTheProductionIsSentAgain()
    {
        await using var world = await ProductionWorld.SentAsync();
        world.Answer = new SealDeliveryResult(SealDeliveryFailure.DestinationAnswered, 500);

        _ = await world.MakeAsync(progress: world.Release.Progress);
        var page = await PageAsync(world, world.Release.Inner.Curator);

        Assert.Contains("A produção parou em: Selo.", page.Page, StringComparison.Ordinal);
        Assert.Contains("o selo não chegou ao destino configurado", page.Page, StringComparison.Ordinal);
        Assert.Contains("Produzir de novo", page.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task FailureBeforeTheFirstAnswerIsNotToldAsAnApprovalThatDoesNotHold()
    {
        await using var world = await ProductionWorld.ApprovedAsync();
        var progress = world.Release.Progress;
        world.WhenAt(ExportRunCheck.Chain, progress, await world.SendAgainAsync(), () => throw new InvalidOperationException("zqx"));

        _ = await world.MakeAsync(isManual: true, progress);
        var page = await PageAsync(world, world.Release.Inner.Curator);

        Assert.Equal("blocked:3", await world.StatesAsync());
        Assert.Contains("esta conferência não pôde ser feita", page.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("a aprovação não vale mais", page.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("Passou", page.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task CurationOfAnotherDomainNeitherFollowsItNorSendsIt()
    {
        await using var world = await ProductionWorld.ApprovedAsync();
        var other = world.Release.Inner.Other;

        var page = await PageAsync(world, other);
        var sent = await SendAsync(world, other);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound, "none"), (page.Status, sent.Status, await world.StatesAsync()));
    }

    [DatabaseFact]
    public async Task SetThatChangedAfterTheApprovalIsToldAndNotSentAgain()
    {
        await using var world = await ProductionWorld.SentAsync();
        await world.Release.EmptyOneAsync();

        _ = await world.MakeAsync(progress: world.Release.Progress);
        var page = await PageAsync(world, world.Release.Inner.Curator);

        Assert.Equal("blocked:3", await world.StatesAsync());
        Assert.Contains("o conjunto mudou depois da aprovação. Faça outro pedido.", page.Page, StringComparison.Ordinal);
        Assert.Contains("O que mudou", page.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("id=\"produzir\"", page.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task FindingIsStillToldAfterTheServerForgetsWhatItOnlyKnew()
    {
        await using var world = await ProductionWorld.SentAsync(Planted);

        _ = await world.MakeAsync(progress: world.Release.Progress);
        var known = await PageAsync(world, world.Release.Inner.Curator);
        _ = await world.SendAgainAsync();
        _ = await world.MakeAsync(progress: new ReleaseProgress());
        var forgotten = await PageAsync(world, world.Release.Inner.Curator);

        Assert.All([known, forgotten], page => Assert.Contains("há o que parece dado pessoal no que sairia.", page.Page, StringComparison.Ordinal));
        Assert.All([known, forgotten], page => Assert.Contains("forma de documento", page.Page, StringComparison.Ordinal));
        Assert.DoesNotContain("id=\"sem-detalhe\"", known.Page, StringComparison.Ordinal);
        Assert.Contains("id=\"sem-detalhe\"", forgotten.Page, StringComparison.Ordinal);
        Assert.All([known, forgotten], page => Assert.DoesNotContain(Planted, page.Page, StringComparison.Ordinal));
    }

    [DatabaseFact]
    public async Task BrokenChainIsToldWithItsEventAndNothingIsSent()
    {
        await using var world = await ProductionWorld.SentAsync();
        var curator = world.Release.Inner.Curator;
        await world.Release.Inner.BreakTheChainAsync();

        var made = await world.MakeAsync(progress: world.Release.Progress);
        var page = await PageAsync(world, curator);
        var sent = await SendAsync(world, curator);

        Assert.Equal((false, "queued"), (made, await world.StatesAsync()));
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.ServiceUnavailable), (page.Status, sent.Status));
        Assert.All([page, sent], answer => Assert.Contains("a cadeia não confere a partir do evento 1.", answer.Page, StringComparison.Ordinal));
    }

    [DatabaseFact]
    public async Task KeyThatIsNotReadIsNotToldAsAChainThatDoesNotHold()
    {
        await using var world = await ProductionWorld.SentAsync();
        world.Release.Key.IsLost = true;

        _ = await world.MakeAsync(progress: world.Release.Progress);
        world.Release.Key.IsLost = false;
        var page = await PageAsync(world, world.Release.Inner.Curator);

        Assert.Contains("o banco falhou ou a chave mestra não foi lida.", page.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("a cadeia não confere", page.Page, StringComparison.Ordinal);
    }

    private static string ProductionOf(long request) => ScreenPaths.ReleaseOf(ScreenPaths.ReleaseProduction, request);

    private static string SendingOf(long request) => ScreenPaths.ReleaseOf(ScreenPaths.ReleaseProduce, request);

    private static Task<Reply> PageAsync(ProductionWorld world, long person) => world.Release.AnswerAsync(HttpMethod.Get, ProductionOf(world.Request), person);

    private static Task<Reply> SendAsync(ProductionWorld world, long person) => world.Release.AnswerAsync(HttpMethod.Post, SendingOf(world.Request), person, []);
}
