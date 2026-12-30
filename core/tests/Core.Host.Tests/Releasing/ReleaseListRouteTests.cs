using System.Net;
using AngleSharp.Html.Parser;
using Core.Host.Endpoints;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Custody.Verification;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using static Core.Host.Tests.Releasing.ExportDecisionRoutes;

namespace Core.Host.Tests.Releasing;

/// <summary>The list of the exports of the domain behind the real gate: what the address asks for is kept, counted and paged by the server, and a copy found outside is traced by its mark.</summary>
[Trait("Category", "Database")]
public sealed class ReleaseListRouteTests
{
    private const string Unknown = "ZXWVTSRQPNML";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task ListIsFilteredAndPaged()
    {
        await using var world = await DeliveredAsync();
        long last = 0;
        for (var asked = 0; asked <= ExportPage.Size; asked++)
        {
            last = await AskedAsync(world.Release, check: null);
        }

        await world.Release.Inner.Submissions.Database.ExecuteAsSuperuserAsync(
            $"ALTER TABLE content.export_request DISABLE TRIGGER USER; UPDATE content.export_request SET requested_at = '2026-01-05 12:00:00+00' WHERE id = {last}");
        var content = await world.Release.Inner.ScalarAsync("SELECT content_digest FROM content.export_run");

        var waiting = await RowsAsync(world, "?situacao=Waiting");
        var rest = await RowsAsync(world, "?situacao=Waiting&pagina=2");
        var delivered = Assert.Single(await RowsAsync(world, "?situacao=Delivered"));
        var day = Assert.Single(await RowsAsync(world, "?de=2026-01-05&ate=2026-01-05"));

        Assert.Equal((ExportPage.Size, $"Exportação {last}"), (waiting.Length, waiting[0][0]));
        Assert.Equal($"Exportação {last - ExportPage.Size}", Assert.Single(rest)[0]);
        Assert.Equal(($"Exportação {world.Request}", $"Conteúdo {content[..12]}"), (delivered[0], delivered[5]));
        Assert.StartsWith("Entregue em ", delivered[1], StringComparison.Ordinal);
        Assert.Equal(($"Exportação {last}", "05/01/2026", "Ainda não produzido"), (day[0], day[4], day[5]));
    }

    [DatabaseFact]
    public async Task FilterInUseLeavesOutWhatIsToBeDecided()
    {
        await using var world = await ReleaseWorld.StartAsync();
        _ = await AskedAsync(world);

        var whole = await world.AnswerAsync(HttpMethod.Get, ScreenPaths.Releases, world.Inner.Second);
        var filtered = await world.AnswerAsync(HttpMethod.Get, $"{ScreenPaths.Releases}?situacao=Waiting", world.Inner.Second);

        Assert.All([(whole, true), (filtered, false)], answered =>
        {
            var page = new HtmlParser().ParseDocument(answered.Item1.Page);
            Assert.Equal(answered.Item2, page.QuerySelector("[aria-labelledby='decidir-legenda']") is not null);
            Assert.NotNull(page.QuerySelector("[aria-labelledby='pedidos-legenda']"));
        });
    }

    [DatabaseFact]
    public async Task MarkFindsItsDelivery()
    {
        await using var world = await DeliveredAsync();
        _ = await AskedAsync(world.Release, check: null);

        var found = Assert.Single(await RowsAsync(world, $"?marca={ReleaseCase.Mark}"));

        Assert.Equal($"Exportação {world.Request}", found[0]);
        Assert.Empty(await RowsAsync(world, $"?marca={Unknown}"));
        AssertUntold(world.Release, (await world.Release.AnswerAsync(HttpMethod.Get, $"{ScreenPaths.Releases}?marca={ReleaseCase.Mark}", world.Release.Inner.Curator)).Page);
    }

    [DatabaseFact]
    public async Task MarkOfAnotherDomainAnswersAsOneThatDoesNotExist()
    {
        await using var world = await DeliveredAsync();
        var elsewhere = await ReleaseWorld.PersonAsync(world.Release.Inner, "zqx-curadora-de-fora", PersonFunctions.Curation, SubmissionWorld.OtherDomain);

        var there = await world.Release.AnswerAsync(HttpMethod.Get, $"{ScreenPaths.Releases}?marca={ReleaseCase.Mark}", elsewhere);
        var none = await world.Release.AnswerAsync(HttpMethod.Get, $"{ScreenPaths.Releases}?marca={Unknown}", elsewhere);

        ReleaseWorld.AssertStatus(HttpStatusCode.OK, there);
        Assert.Contains("Nenhuma exportação com esta marca.", there.Page, StringComparison.Ordinal);
        Assert.Equal((none.Status, none.Page.Replace(Unknown, ReleaseCase.Mark, StringComparison.Ordinal)), (there.Status, there.Page));
    }

    // The export of the first request, made and taken by who asked for it, under the mark of the case.
    internal static async Task<ProductionWorld> DeliveredAsync()
    {
        var world = await ProductionWorld.SentAsync();
        Assert.True(await world.MakeAsync());
        var inner = world.Release.Inner;
        var set = new ExportDeliverySet(
            await inner.ScalarAsync("SELECT selection_digest FROM content.export_request"), await inner.ScalarAsync("SELECT condition FROM content.export_request"));
        var content = await inner.ScalarAsync("SELECT content_digest FROM content.export_run");
        var source = inner.Submissions.DataSource;
        var delivered = await new ExportDeliveries(source, new CustodyVerifier(source, TimeProvider.System), TimeProvider.System).DeliverAsync(
            new CampaignAct(SubmissionWorld.Domain, inner.Curator), world.Request, new ExportDelivery(_ => set, ReleaseCase.Mark, content, new string('7', 64)), Token);
        Assert.Equal(CampaignOutcome.Done, delivered.Outcome);
        return world;
    }

    private static async Task<string[][]> RowsAsync(ProductionWorld world, string address)
    {
        var answer = await world.Release.AnswerAsync(HttpMethod.Get, ScreenPaths.Releases + address, world.Release.Inner.Curator);
        ReleaseWorld.AssertStatus(HttpStatusCode.OK, answer);
        var page = await new HtmlParser().ParseDocumentAsync(answer.Page, TestContext.Current.CancellationToken);
        return page.QuerySelector("[aria-labelledby='pedidos-legenda']") is { } table ? ScreenPattern.RowsOf(table) : [];
    }
}
