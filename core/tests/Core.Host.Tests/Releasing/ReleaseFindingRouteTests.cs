using System.Globalization;
using System.Net;
using Core.Host.Endpoints;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content.Exporting;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using static Core.Host.Tests.Releasing.ExportDecisionRoutes;

namespace Core.Host.Tests.Releasing;

/// <summary>Who opens the stretch of a finding and releases it, what the chain keeps of each opening, and what is told to nobody.</summary>
[Trait("Category", "Database")]
public sealed class ReleaseFindingRouteTests
{
    private const string Written = "000.000.000-01";
    private const string Released = "SELECT count(*)::text FROM content.export_finding WHERE released_at IS NOT NULL";
    private const string ReadBySomeone = "SELECT COALESCE(string_agg(actor_person_id || ':' || item_id, ',' ORDER BY sequence), '') FROM public.custody_event WHERE step = 'pseudonymized_text_read' AND actor_person_id IS NOT NULL";

    [DatabaseFact]
    public async Task ApproverOpensTheStretchReleasesItAndTheProductionPasses()
    {
        await using var world = await StoppedAsync();
        var (release, route, second) = (world.Release, await RouteAsync(world), world.Release.Inner.Second);
        var before = await release.Inner.ScalarAsync(ReadBySomeone);

        var listed = await release.AnswerAsync(HttpMethod.Get, ProductionOf(world), second);
        var opened = await release.AnswerAsync(HttpMethod.Get, route, second);
        var read = await release.Inner.ScalarAsync(ReadBySomeone);
        var sent = await SendAsync(release, route, second, nameof(ExportReleaseReason.InventedExample));
        var again = await release.AnswerAsync(HttpMethod.Get, route, second);
        var emptied = await release.AnswerAsync(HttpMethod.Get, ProductionOf(world), second);
        _ = await world.SendAgainAsync();
        _ = await world.MakeAsync();

        Assert.Contains(route, listed.Page, StringComparison.Ordinal);
        Assert.DoesNotContain(Written, listed.Page, StringComparison.Ordinal);
        Assert.Contains("Tudo foi liberado.", emptied.Page, StringComparison.Ordinal);
        ReleaseWorld.AssertStatus(HttpStatusCode.OK, opened);
        Assert.Contains(Written, opened.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqx " + Written, opened.Page, StringComparison.Ordinal);
        Assert.Equal((string.Empty, $"{second}:{await release.Inner.ScalarAsync("SELECT item_id::text FROM content.export_finding")}"), (before, read));
        Assert.All([sent, again], answer => Assert.Equal((HttpStatusCode.SeeOther, ProductionOf(world)), (answer.Status, answer.Location)));
        Assert.Equal("blocked:10,ready:made", await world.StatesAsync());
        AssertNotLogged(world);
    }

    [DatabaseFact]
    public async Task NobodyElseFindsTheRoute()
    {
        await using var world = await StoppedAsync();
        var (release, route) = (world.Release, await RouteAsync(world));
        var third = await ReleaseWorld.PersonAsync(release.Inner, "zqx-terceira", PersonFunctions.Curation, SubmissionWorld.Domain);

        foreach (var person in new[] { release.Inner.Curator, third })
        {
            Assert.DoesNotContain(route, (await release.AnswerAsync(HttpMethod.Get, ProductionOf(world), person)).Page, StringComparison.Ordinal);
            ReleaseWorld.AssertStatus(HttpStatusCode.NotFound, await release.AnswerAsync(HttpMethod.Get, route, person));
            ReleaseWorld.AssertStatus(HttpStatusCode.NotFound, await SendAsync(release, route, person, nameof(ExportReleaseReason.Amount)));
        }

        ReleaseWorld.AssertStatus(HttpStatusCode.NotFound, await release.AnswerAsync(HttpMethod.Get, ScreenPaths.ReleaseFindingOf(world.Request, 999), release.Inner.Second));
        Assert.Equal(("0", string.Empty), (await release.Inner.ScalarAsync(Released), await release.Inner.ScalarAsync(ReadBySomeone)));
    }

    [DatabaseFact]
    public async Task ReasonOutsideTheListReleasesNothingAndIsAskedForAgain()
    {
        await using var world = await StoppedAsync();
        var route = await RouteAsync(world);

        foreach (var typed in new[] { "", "0", "amount", "Amount,Other" })
        {
            var sent = await SendAsync(world.Release, route, world.Release.Inner.Second, typed);
            ReleaseWorld.AssertStatus(HttpStatusCode.BadRequest, sent);
            Assert.Contains("Escolha o motivo.", sent.Page, StringComparison.Ordinal);
        }

        Assert.Equal("0", await world.Release.Inner.ScalarAsync(Released));
    }

    [DatabaseFact]
    public async Task ReadingTheChainDoesNotTakeShowsNoStretch()
    {
        await using var world = await StoppedAsync();
        var route = await RouteAsync(world);
        await world.Release.Inner.RefuseInTheChainAsync("pseudonymized_text_read");

        var opened = await world.Release.AnswerAsync(HttpMethod.Get, route, world.Release.Inner.Second);

        ReleaseWorld.AssertStatus(HttpStatusCode.ServiceUnavailable, opened);
        Assert.Contains("a cadeia de custódia não aceitou o registro", opened.Page, StringComparison.Ordinal);
        Assert.DoesNotContain(Written, opened.Page, StringComparison.Ordinal);
        AssertNotLogged(world);
    }

    [DatabaseFact]
    public async Task ReleaseTheChainDoesNotTakeReleasesNothing()
    {
        await using var world = await StoppedAsync();
        var route = await RouteAsync(world);
        await world.Release.Inner.RefuseInTheChainAsync("export_released");

        var sent = await SendAsync(world.Release, route, world.Release.Inner.Second, nameof(ExportReleaseReason.Amount));

        ReleaseWorld.AssertStatus(HttpStatusCode.ServiceUnavailable, sent);
        Assert.DoesNotContain(Written, sent.Page, StringComparison.Ordinal);
        Assert.Equal("0", await world.Release.Inner.ScalarAsync(Released));
    }

    [DatabaseFact]
    public async Task KeyThatCannotBeReadShowsNoStretch()
    {
        await using var world = await StoppedAsync();
        var route = await RouteAsync(world);
        world.Release.Key.IsLost = true;

        var opened = await world.Release.AnswerAsync(HttpMethod.Get, route, world.Release.Inner.Second);

        ReleaseWorld.AssertStatus(HttpStatusCode.ServiceUnavailable, opened);
        Assert.Contains("este trecho não pôde ser aberto", opened.Page, StringComparison.Ordinal);
        Assert.Equal(string.Empty, await world.Release.Inner.ScalarAsync(ReadBySomeone));
    }

    private static async Task<ProductionWorld> StoppedAsync()
    {
        var world = await ProductionWorld.SentAsync("zqx " + Written);
        _ = await world.MakeAsync();
        Assert.Equal("blocked:10", await world.StatesAsync());
        return world;
    }

    private static async Task<string> RouteAsync(ProductionWorld world) => ScreenPaths.ReleaseFindingOf(
        world.Request,
        long.Parse(await world.Release.Inner.ScalarAsync("SELECT min(id)::text FROM content.export_finding"), CultureInfo.InvariantCulture));

    private static string ProductionOf(ProductionWorld world) => ScreenPaths.ReleaseOf(ScreenPaths.ReleaseProduction, world.Request);

    private static void AssertNotLogged(ProductionWorld world)
    {
        Assert.NotEmpty(world.Release.Logged);
        Assert.All(world.Release.Logged, line => Assert.DoesNotContain("000.000", line, StringComparison.Ordinal));
    }
}
