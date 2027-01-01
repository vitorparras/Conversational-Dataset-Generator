using System.Globalization;
using System.Net;
using Core.Host.Endpoints;
using Core.Host.Screens;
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
        Assert.Equal((HttpStatusCode.SeeOther, $"{ProductionOf(world)}?{ReleaseProductionScreen.ReleasedMark}"), (sent.Status, sent.Location));
        Assert.Equal((HttpStatusCode.SeeOther, ProductionOf(world)), (again.Status, again.Location));
        Assert.Contains("trecho liberado.", (await release.AnswerAsync(HttpMethod.Get, sent.Location!, second)).Page, StringComparison.Ordinal);
        Assert.DoesNotContain("trecho liberado.", emptied.Page, StringComparison.Ordinal);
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
    public async Task ApprovalThatRanOutAfterTheStretchWasOpenedReleasesNothing()
    {
        await using var world = await StoppedAsync();
        var (release, route, second) = (world.Release, await RouteAsync(world), world.Release.Inner.Second);

        var opened = await release.AnswerAsync(HttpMethod.Get, route, second);
        await release.Inner.Submissions.Database.ExecuteAsSuperuserAsync(
            $"ALTER TABLE content.export_decision DISABLE TRIGGER USER; UPDATE content.export_decision SET valid_until = clock_timestamp() WHERE request_id = {world.Request}");
        var sent = await SendAsync(release, route, second, nameof(ExportReleaseReason.Amount));
        var again = await release.AnswerAsync(HttpMethod.Get, route, second);

        ReleaseWorld.AssertStatus(HttpStatusCode.OK, opened);
        Assert.All([sent, again], answer => ReleaseWorld.AssertStatus(HttpStatusCode.NotFound, answer));
        Assert.Equal("0", await release.Inner.ScalarAsync(Released));
    }

    [DatabaseFact]
    public async Task WhoCuratesAnotherDomainDoesNotFindTheRoute()
    {
        await using var world = await StoppedAsync();
        var (release, route) = (world.Release, await RouteAsync(world));
        var stranger = await ReleaseWorld.PersonAsync(release.Inner, "zqx-de-outro", PersonFunctions.Curation, SubmissionWorld.OtherDomain);

        var opened = await release.AnswerAsync(HttpMethod.Get, route, stranger);
        var sent = await SendAsync(release, route, stranger, nameof(ExportReleaseReason.Amount));

        Assert.All([opened, sent], answer => ReleaseWorld.AssertStatus(HttpStatusCode.NotFound, answer));
        Assert.Equal(("0", string.Empty), (await release.Inner.ScalarAsync(Released), await release.Inner.ScalarAsync(ReadBySomeone)));
    }

    [DatabaseFact]
    public async Task FindingIsNotFoundUnderAnotherRequest()
    {
        await using var world = await StoppedAsync();
        var (release, second) = (world.Release, world.Release.Inner.Second);
        var other = await AskedAsync(release);
        ReleaseWorld.AssertStatus(HttpStatusCode.SeeOther, await SendAsync(release, ApproveOf(other), second));
        var route = ScreenPaths.ReleaseFindingOf(other, await FindingAsync(world, "itens.jsonl"));

        var opened = await release.AnswerAsync(HttpMethod.Get, route, second);
        var sent = await SendAsync(release, route, second, nameof(ExportReleaseReason.Amount));

        Assert.All([opened, sent], answer => ReleaseWorld.AssertStatus(HttpStatusCode.NotFound, answer));
        Assert.Equal("0", await release.Inner.ScalarAsync(Released));
    }

    [DatabaseFact]
    public async Task StretchThatIsNoLongerThereIsNeitherShownNorReleased()
    {
        await using var world = await StoppedInTheSheetAsync("zqx " + Written);
        var (release, second) = (world.Release, world.Release.Inner.Second);
        var route = ScreenPaths.ReleaseFindingOf(world.Request, await FindingAsync(world, "ficha.md"));

        var opened = await release.AnswerAsync(HttpMethod.Get, route, second);
        await release.DeclareAsync("zqx zqx zqx zqx zqx zqx");
        var changed = await release.AnswerAsync(HttpMethod.Get, route, second);
        var sent = await SendAsync(release, route, second, nameof(ExportReleaseReason.Amount));
        var held = await release.Inner.ScalarAsync(Released);
        await release.DeclareAsync("zqx " + Written);
        var back = await SendAsync(release, route, second, nameof(ExportReleaseReason.InventedExample));

        Assert.Contains(Written, opened.Page, StringComparison.Ordinal);
        Assert.All([changed, sent], answer =>
        {
            ReleaseWorld.AssertStatus(HttpStatusCode.ServiceUnavailable, answer);
            Assert.Contains("este trecho não pôde ser aberto", answer.Page, StringComparison.Ordinal);
            Assert.DoesNotContain("zqx zqx", answer.Page, StringComparison.Ordinal);
            Assert.DoesNotContain($"name=\"{ReleaseDecisionEndpoint.ReasonField}\"", answer.Page, StringComparison.Ordinal);
        });
        ReleaseWorld.AssertStatus(HttpStatusCode.SeeOther, back);
        Assert.Equal(("0", "1", string.Empty), (held, await release.Inner.ScalarAsync(Released), await release.Inner.ScalarAsync(ReadBySomeone)));
    }

    [DatabaseFact]
    public async Task OpinionThatNoLongerHoldsAsksForAnotherAndReleasesNothing()
    {
        await using var world = await StoppedInTheSheetAsync("zqx " + Written);
        var (release, second) = (world.Release, world.Release.Inner.Second);
        var route = ScreenPaths.ReleaseFindingOf(world.Request, await FindingAsync(world, "ficha.md"));
        await release.EmptyOneAsync();

        var opened = await release.AnswerAsync(HttpMethod.Get, route, second);
        var sent = await SendAsync(release, route, second, nameof(ExportReleaseReason.Amount));

        Assert.All([opened, sent], answer =>
        {
            ReleaseWorld.AssertStatus(HttpStatusCode.ServiceUnavailable, answer);
            Assert.Contains("é preciso parecer e pedido novos", answer.Page, StringComparison.Ordinal);
            Assert.DoesNotContain("produzir de novo", answer.Page, StringComparison.Ordinal);
            Assert.DoesNotContain(Written, answer.Page, StringComparison.Ordinal);
        });
        Assert.Equal("0", await release.Inner.ScalarAsync(Released));
    }

    [DatabaseFact]
    public async Task NameOfTheMapIsOpenedAndReleasedInTheItemAndOutsideIt()
    {
        await using var world = await StoppedInTheSheetAsync(ReversalScreensWorld.Original, "zqx " + ReversalScreensWorld.Original);
        var (release, second) = (world.Release, world.Release.Inner.Second);

        var found = await release.Inner.ScalarAsync("SELECT string_agg(id::text, ',' ORDER BY id) FROM content.export_finding");
        List<string> pages = [];

        // The digits of the name may be accused as a contact too, and each finding is released on its own.
        foreach (var route in found.Split(',').Select(id => ScreenPaths.ReleaseFindingOf(world.Request, long.Parse(id, CultureInfo.InvariantCulture))))
        {
            var opened = await release.AnswerAsync(HttpMethod.Get, route, second);
            ReleaseWorld.AssertStatus(HttpStatusCode.OK, opened);
            pages.Add(opened.Page);
            ReleaseWorld.AssertStatus(HttpStatusCode.SeeOther, await SendAsync(release, route, second, nameof(ExportReleaseReason.Other)));
        }

        Assert.Equal(2, pages.Count(page => page.Contains(ReversalScreensWorld.Original, StringComparison.Ordinal)));
        Assert.Equal(
            "ficha.md,itens.jsonl",
            await release.Inner.ScalarAsync("SELECT string_agg(file, ',' ORDER BY file) FROM content.export_finding WHERE kind = 'map_name' AND released_at IS NOT NULL"));
        _ = await world.SendAgainAsync();
        _ = await world.MakeAsync();
        Assert.Equal("blocked:10,ready:made", await world.StatesAsync());
    }

    [DatabaseFact]
    public async Task MapTheChainDoesNotTakeShowsNoStretch()
    {
        await using var world = await StoppedInTheSheetAsync(ReversalScreensWorld.Original);
        var route = ScreenPaths.ReleaseFindingOf(world.Request, await FindingAsync(world, "ficha.md", "map_name"));
        await world.Release.Inner.RefuseInTheChainAsync("reversal_entries_read");

        var opened = await world.Release.AnswerAsync(HttpMethod.Get, route, world.Release.Inner.Second);
        var sent = await SendAsync(world.Release, route, world.Release.Inner.Second, nameof(ExportReleaseReason.Other));

        Assert.All([opened, sent], answer =>
        {
            ReleaseWorld.AssertStatus(HttpStatusCode.ServiceUnavailable, answer);
            Assert.Contains("a cadeia de custódia não aceitou o registro", answer.Page, StringComparison.Ordinal);
            Assert.DoesNotContain(ReversalScreensWorld.Original, answer.Page, StringComparison.Ordinal);
        });
        Assert.Equal("0", await world.Release.Inner.ScalarAsync(Released));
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
        var sent = await SendAsync(world.Release, route, world.Release.Inner.Second, nameof(ExportReleaseReason.Other));

        Assert.All([opened, sent], answer =>
        {
            ReleaseWorld.AssertStatus(HttpStatusCode.ServiceUnavailable, answer);
            Assert.Contains("a cadeia de custódia não aceitou o registro", answer.Page, StringComparison.Ordinal);
            Assert.DoesNotContain(Written, answer.Page, StringComparison.Ordinal);
        });
        Assert.Equal("0", await world.Release.Inner.ScalarAsync(Released));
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

    /// <summary>A production stopped by what the legal basis says, which only the sheet has.</summary>
    private static async Task<ProductionWorld> StoppedInTheSheetAsync(string legalBasis, string first = "zqx um")
    {
        var world = await ProductionWorld.SentAsync(first);
        await world.Release.DeclareAsync(legalBasis);
        _ = await world.MakeAsync();
        Assert.Equal("blocked:10", await world.StatesAsync());
        return world;
    }

    private static async Task<string> RouteAsync(ProductionWorld world) => ScreenPaths.ReleaseFindingOf(world.Request, await FindingAsync(world, "itens.jsonl"));

    private static async Task<long> FindingAsync(ProductionWorld world, string file, string kind = "%") => long.Parse(
        await world.Release.Inner.ScalarAsync($"SELECT min(id)::text FROM content.export_finding WHERE file = '{file}' AND kind LIKE '{kind}'"), CultureInfo.InvariantCulture);

    private static string ProductionOf(ProductionWorld world) => ScreenPaths.ReleaseOf(ScreenPaths.ReleaseProduction, world.Request);

    private static void AssertNotLogged(ProductionWorld world)
    {
        Assert.NotEmpty(world.Release.Logged);
        Assert.All(world.Release.Logged, line => Assert.DoesNotContain("000.000", line, StringComparison.Ordinal));
    }
}
