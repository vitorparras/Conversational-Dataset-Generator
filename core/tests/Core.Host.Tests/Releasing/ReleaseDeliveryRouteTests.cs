using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Core.Export.Writing;
using Core.Host.Endpoints;
using Core.Host.Releasing;
using Core.Host.Screens;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Tests.Fixtures;
using static Core.Host.Tests.Releasing.ExportDecisionRoutes;

namespace Core.Host.Tests.Releasing;

/// <summary>An export is taken once, by who asked for it, behind the real gate: what arrives is what was produced, with a mark of its own, and the chain says so.</summary>
[Trait("Category", "Database")]
public sealed class ReleaseDeliveryRouteTests
{
    private const string Kept = "SELECT (SELECT count(*) FROM content.export_delivery) || '|' || (SELECT count(*) FROM public.custody_event WHERE step = 'export_delivered')";
    // The delivery verifies the chain before it is recorded, and that verification is an event too, after the manifest was written.
    private const string TopWhenWritten =
        "SELECT sequence || ':' || encode(digest, 'hex') FROM public.custody_event WHERE sequence < (SELECT max(sequence) FROM public.custody_event WHERE step = 'verify_chain' "
        + "AND sequence < (SELECT max(sequence) FROM public.custody_event WHERE step = 'export_delivered')) ORDER BY sequence DESC LIMIT 1";
    private const string LastReference = "SELECT reference FROM public.custody_event WHERE step = 'export_delivered' ORDER BY sequence DESC LIMIT 1";
    private const string Document = "000.000.000-01";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task DeliveredFileMatchesTheDigestOfTheChain()
    {
        await using var world = await ProductionWorld.MadeAsync();
        var (release, curator) = (world.Release, world.Release.Inner.Curator);

        var confirming = await PageAsync(world, curator);
        var taken = await release.TakeAsync(world.Request, curator);
        var after = await PageAsync(world, curator);

        var chain = PartsOf(await release.Inner.ScalarAsync(LastReference));
        var files = FilesOf(taken);
        var manifest = JsonNode.Parse(files[DatasetManifest.Name])!;
        Assert.Contains(ReleaseCase.Recipient, confirming.Page, StringComparison.Ordinal);
        Assert.Equal((HttpStatusCode.OK, "application/zip"), (taken.Status, taken.Type));
        Assert.Equal(chain["arquivo"], Convert.ToHexStringLower(SHA256.HashData(taken.Body)));
        Assert.Equal(chain["conteudo"], Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(files[DatasetArchive.SumsName]))));
        Assert.Equal(await release.Inner.ScalarAsync("SELECT content_digest FROM content.export_run"), chain["conteudo"]);
        Assert.Equal((chain["marca"], chain["condicao"]), ((string?)manifest["marca"], (string?)manifest["condicao_de_uso"]));
        Assert.Equal(await release.Inner.ScalarAsync(TopWhenWritten), $"{manifest["topo_da_cadeia"]!["sequencia"]}:{manifest["topo_da_cadeia"]!["resumo"]}");
        Assert.Equal(SealProtection.InTheManifest(SealSituation.Manual), (string?)manifest["selo"]);
        Assert.All([chain["marca"], chain["conteudo"], chain["arquivo"]], said => Assert.Contains(said, after.Page, StringComparison.Ordinal));
        AssertUntold(release, [after.Page, .. files.Values]);
    }

    [DatabaseFact]
    public async Task AnswerIsNeverCached()
    {
        await using var world = await ProductionWorld.MadeAsync();

        var taken = await world.Release.TakeAsync(world.Request, world.Release.Inner.Curator);

        Assert.Equal(("no-store", $"attachment; filename=exportacao-{world.Request}.zip"), (taken.Cache, taken.Disposition?.Split("; filename*", 2)[0]));
    }

    [DatabaseFact]
    public async Task SecondRetrievalIsRefusedAndNeitherIsAnythingProducedAgain()
    {
        await using var world = await ProductionWorld.MadeAsync();
        var (release, curator) = (world.Release, world.Release.Inner.Curator);
        AssertTaken(await release.TakeAsync(world.Request, curator));

        var second = await release.TakeAsync(world.Request, curator);
        var produced = await release.AnswerAsync(HttpMethod.Post, ScreenPaths.ReleaseOf(ScreenPaths.ReleaseProduce, world.Request), curator, []);
        var filled = await release.AnswerAsync(HttpMethod.Get, $"{ScreenPaths.ReleaseNew}?{ReleaseAsked.AgainKey}={world.Request}", curator);

        AssertRefused(HttpStatusCode.Conflict, "faça outro pedido", second);
        Assert.Equal((HttpStatusCode.SeeOther, DeliveryOf(world)), (produced.Status, produced.Location));
        Assert.Contains(ReleaseCase.Recipient, filled.Page, StringComparison.Ordinal);
        Assert.Equal(("1|1", "ready:made"), (await release.Inner.ScalarAsync(Kept), await world.StatesAsync()));
    }

    [DatabaseFact]
    public async Task TwoRetrievalsAtOnceDeliverOnce()
    {
        await using var world = await ProductionWorld.MadeAsync();
        var (release, curator) = (world.Release, world.Release.Inner.Curator);

        var both = await Task.WhenAll(release.TakeAsync(world.Request, curator), release.TakeAsync(world.Request, curator));

        AssertTaken(Assert.Single(both, taken => taken.Status == HttpStatusCode.OK));
        AssertRefused(HttpStatusCode.Conflict, "faça outro pedido", Assert.Single(both, taken => taken.Status != HttpStatusCode.OK));
        Assert.Equal("1|1", await release.Inner.ScalarAsync(Kept));
    }

    [DatabaseFact]
    public async Task TwoDeliveriesDifferOnlyInTheManifest()
    {
        await using var world = await ProductionWorld.MadeAsync();
        var (release, curator) = (world.Release, world.Release.Inner.Curator);
        var one = FilesOf(await release.TakeAsync(world.Request, curator));
        await world.MakeAnotherAsync();

        var other = FilesOf(await release.TakeAsync(world.Request, curator));

        var (first, second) = (JsonNode.Parse(one[DatasetManifest.Name])!.AsObject(), JsonNode.Parse(other[DatasetManifest.Name])!.AsObject());
        Assert.Equal([DatasetManifest.Name], one.Where(file => other[file.Key] != file.Value).Select(file => file.Key));
        Assert.Equal(one.Count, other.Count);
        Assert.Equal(["marca", "topo_da_cadeia"], first.Where(field => !JsonNode.DeepEquals(field.Value, second[field.Key])).Select(field => field.Key));
    }

    [DatabaseFact]
    public async Task AnotherPersonCannotRetrieve()
    {
        await using var world = await ProductionWorld.MadeAsync();
        var (release, second, other) = (world.Release, world.Release.Inner.Second, world.Release.Inner.Other);
        var opened = await release.Inner.ScalarAsync(Opened);

        var page = await PageAsync(world, second);
        var taken = await release.TakeAsync(world.Request, second);
        var elsewhere = await PageAsync(world, other);
        var takenElsewhere = await release.TakeAsync(world.Request, other);

        Assert.Contains("Só quem pediu retira", page.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("id=\"retirar\"", page.Page, StringComparison.Ordinal);
        Assert.Equal([HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound], [taken.Status, elsewhere.Status, takenElsewhere.Status]);
        Assert.Equal((opened, "0|0"), (await release.Inner.ScalarAsync(Opened), await release.Inner.ScalarAsync(Kept)));
        AssertUntold(release, page.Page);
    }

    [DatabaseFact]
    public async Task ChangedSetIsNotDelivered()
    {
        await using var world = await ProductionWorld.MadeAsync();
        await world.Release.EmptyOneAsync();

        var page = await PageAsync(world, world.Release.Inner.Curator);
        var taken = await world.Release.TakeAsync(world.Request, world.Release.Inner.Curator);

        Assert.Contains("id=\"pedir\"", page.Page, StringComparison.Ordinal);
        AssertRefused(HttpStatusCode.Conflict, "o conjunto mudou depois da produção", taken);
        Assert.Equal("0|0", await world.Release.Inner.ScalarAsync(Kept));
    }

    /// <summary>The set is the one approved, and its texts do not open: a loss that was declared is for a new production to tell, and a label not loaded now is for another try.</summary>
    [DatabaseTheory]
    [InlineData(true, HttpStatusCode.Conflict, "a conferência final não passou", true)]
    [InlineData(false, HttpStatusCode.ServiceUnavailable, "ou uma chave não foi lida", false)]
    public async Task TextThatDoesNotOpenIsNotDelivered(bool isLost, HttpStatusCode status, string said, bool producesAgain)
    {
        const string Label = "texto-bruto/1/v1";
        await using var world = await ProductionWorld.MadeAsync();
        var release = world.Release;
        Assert.True(KeyLossScope.TryRead(Label, out var scope));
        if (isLost)
        {
            var declared = await new CustodyChain(release.Inner.Submissions.DataSource).AppendAsync(CustodyEvent.KeyLossDeclared(scope!, KeyLossAttempts.SafekeepingCopy), Token);
            Assert.Equal(CustodyOutcome.Appended, declared.Outcome);
        }
        else
        {
            release.Key.Unloaded = Label;
        }

        var taken = await release.TakeAsync(world.Request, release.Inner.Curator);

        AssertRefused(status, said, taken);
        Assert.Equal(producesAgain, TextOf(taken).Contains("id=\"produzir\"", StringComparison.Ordinal));
        Assert.Equal("0|0", await release.Inner.ScalarAsync(Kept));
    }

    /// <summary>What an update of the system changes in the files keeps them from leaving as they were produced, until they are produced again.</summary>
    [DatabaseFact]
    public async Task FileThatAnUpdateChangedIsRefusedUntilItIsProducedAgain()
    {
        await using var world = await ProductionWorld.MadeAsync();
        var (release, curator) = (world.Release, world.Release.Inner.Curator);
        await release.DeclareAsync("zqx-outra-base (art. 0)");

        var refused = await release.TakeAsync(world.Request, curator);
        var kept = await release.Inner.ScalarAsync(Kept);
        var sent = await release.AnswerAsync(HttpMethod.Post, ScreenPaths.ReleaseOf(ScreenPaths.ReleaseProduce, world.Request), curator, []);
        _ = await world.MakeAsync();

        AssertRefused(HttpStatusCode.Conflict, "o sistema ou a configuração mudou depois da produção", refused);
        Assert.Contains("id=\"produzir\"", TextOf(refused), StringComparison.Ordinal);
        Assert.Equal((HttpStatusCode.SeeOther, "0|0", "ready:made,ready:made"), (sent.Status, kept, await world.StatesAsync()));
        AssertTaken(await release.TakeAsync(world.Request, curator));
    }

    [DatabaseFact]
    public async Task ApprovalThatRanOutLeadsToAnotherRequestAndNothingIsProducedAgain()
    {
        await using var world = await ProductionWorld.MadeAsync();
        var (release, curator) = (world.Release, world.Release.Inner.Curator);
        await release.Inner.Submissions.Database.ExecuteAsSuperuserAsync(
            "ALTER TABLE content.export_decision DISABLE TRIGGER USER; UPDATE content.export_decision SET valid_until = clock_timestamp()");

        var page = await PageAsync(world, curator);
        var taken = await release.TakeAsync(world.Request, curator);
        _ = await release.AnswerAsync(HttpMethod.Post, ScreenPaths.ReleaseOf(ScreenPaths.ReleaseProduce, world.Request), curator, []);

        Assert.Contains("id=\"pedir\"", page.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("id=\"produzir\"", page.Page, StringComparison.Ordinal);
        AssertRefused(HttpStatusCode.Conflict, "a aprovação venceu", taken);
        Assert.Equal(("0|0", "ready:made"), (await release.Inner.ScalarAsync(Kept), await world.StatesAsync()));
    }

    [DatabaseFact]
    public async Task ExportThatWasNotProducedLeadsToItsProduction()
    {
        await using var world = await ProductionWorld.ApprovedAsync();
        var curator = world.Release.Inner.Curator;

        var page = await PageAsync(world, curator);
        var taken = await world.Release.TakeAsync(world.Request, curator);

        Assert.Equal((HttpStatusCode.SeeOther, ScreenPaths.ReleaseOf(ScreenPaths.ReleaseProduction, world.Request)), (page.Status, page.Location));
        Assert.Equal((HttpStatusCode.SeeOther, "0|0"), (taken.Status, await world.Release.Inner.ScalarAsync(Kept)));
    }

    [DatabaseFact]
    public async Task ChainThatDoesNotTakeTheReadingOpensAndDeliversNothing()
    {
        await using var world = await ProductionWorld.MadeAsync();
        var (release, curator) = (world.Release, world.Release.Inner.Curator);
        await release.Inner.BreakTheChainAsync();

        var page = await PageAsync(world, curator);
        var taken = await release.TakeAsync(world.Request, curator);

        Assert.Equal((HttpStatusCode.ServiceUnavailable, HttpStatusCode.ServiceUnavailable), (page.Status, taken.Status));
        Assert.DoesNotContain("id=\"retirar\"", page.Page, StringComparison.Ordinal);
        Assert.Equal("0|0", await release.Inner.ScalarAsync(Kept));
        AssertUntold(release, page.Page, TextOf(taken));
    }

    /// <summary>The mark is drawn, so one that another delivery has, or that the audit takes for personal data, is drawn again in the same retrieval.</summary>
    [DatabaseFact]
    public async Task MarkThatIsTakenOrStopsTheAuditIsDrawnAgain()
    {
        await using var world = await ProductionWorld.MadeAsync();
        const string First = "BCDFGHJKLMNP";
        const string Second = "ZXWVTSRQPNML";

        var one = await HandAsync(world, Document, First);
        await world.MakeAnotherAsync();
        var other = await HandAsync(world, First, Second);

        Assert.Equal((ReleaseHandoverOutcome.Done, ReleaseHandoverOutcome.Done), (one.Outcome, other.Outcome));
        Assert.Equal($"{First},{Second}", await world.Release.Inner.ScalarAsync("SELECT string_agg(mark, ',' ORDER BY id) FROM content.export_delivery"));
        Assert.Contains($"\"{Second}\"", FilesOf(other.Archive!)[DatasetManifest.Name], StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task MarkIsNotDrawnForeverAndNothingLeavesWithoutOne()
    {
        await using var world = await ProductionWorld.MadeAsync();
        var drawn = 0;

        var handed = await HandAsync(world, () =>
        {
            drawn++;
            return Document;
        });

        Assert.Equal((ReleaseHandoverOutcome.Coincided, 5), (handed.Outcome, drawn));
        Assert.Null(handed.Archive);
        Assert.Equal("0|0", await world.Release.Inner.ScalarAsync(Kept));
    }

    private static Task<ReleaseHandoverResult> HandAsync(ProductionWorld world, params string[] marks)
    {
        var left = new Queue<string>(marks);
        return HandAsync(world, left.Dequeue);
    }

    private static async Task<ReleaseHandoverResult> HandAsync(ProductionWorld world, Func<string> draw)
    {
        var act = new CampaignAct(SubmissionWorld.Domain, world.Release.Inner.Curator);
        var asked = await ExportListing.RequestAsync(world.Release.Inner.Submissions.DataSource, ContentActor.Person(act.PersonId), act.DomainId, world.Request, Token);
        var produced = await world.Runs.LastAsync(act, world.Request, Token);
        return await world.HandoverDrawing(draw).HandAsync(act, asked!, produced!.Content!, Token);
    }

    private static string DeliveryOf(ProductionWorld world) => ScreenPaths.ReleaseOf(ScreenPaths.ReleaseDelivery, world.Request);

    private static Task<Reply> PageAsync(ProductionWorld world, long person) => world.Release.AnswerAsync(HttpMethod.Get, DeliveryOf(world), person);

    private static Dictionary<string, string> PartsOf(string reference) => reference.Split(';').Select(part => part.Split('=', 2)).ToDictionary(part => part[0], part => part[1], StringComparer.Ordinal);

    private static void AssertTaken(Taken taken) => Assert.True(taken is { Status: HttpStatusCode.OK, Type: "application/zip" }, TextOf(taken));

    private static void AssertRefused(HttpStatusCode status, string said, Taken taken)
    {
        Assert.Equal((status, "text/html"), (taken.Status, taken.Type));
        Assert.Contains(said, TextOf(taken), StringComparison.OrdinalIgnoreCase);
    }

    private static string TextOf(Taken taken) => WebUtility.HtmlDecode(Encoding.UTF8.GetString(taken.Body));

    private static Dictionary<string, string> FilesOf(Taken taken)
    {
        AssertTaken(taken);
        return FilesOf(taken.Body);
    }

    private static Dictionary<string, string> FilesOf(byte[] archive)
    {
        using var zip = new ZipArchive(new MemoryStream(archive));
        return zip.Entries.ToDictionary(entry => entry.FullName, ReadOf, StringComparer.Ordinal);

        static string ReadOf(ZipArchiveEntry entry)
        {
            using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
            return reader.ReadToEnd();
        }
    }
}
