using System.Net;
using System.Text.RegularExpressions;
using Core.Host.Endpoints;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests;

/// <summary>
/// The screen of an item of the stock (issue 612) behind the real gates, the real routes and the desk the root registers: only the curation of the domain of work reaches it, an item of
/// another domain answers as one that does not exist, the facts read no text, the pseudonymized text opens only when asked and is never kept by the browser, and an item emptied says when
/// and why, with no text.
/// </summary>
[Trait("Category", "Database")]
public sealed partial class ItemScreenRouteTests
{
    private const string Missing = "/zqx-nao-existe-6120";

    /// <summary>The steps of the reading of a text, of which the facts write none.</summary>
    private const string Readings =
        "SELECT count(*)::text FROM public.custody_event WHERE step IN ('raw_text_read', 'sanitized_text_read', 'pseudonymized_text_read', 'occurrences_read', 'origin_read')";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task ItemRequiresCurationOfTheDomain()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var (item, _) = await world.ItemAsync();

        var missing = await world.GetAsync(Missing, ReversalScreensWorld.Annotator);
        var annotating = await world.GetAsync(ScreenPaths.CollectionItemOf(item), ReversalScreensWorld.Annotator);
        var curating = await world.GetAsync(ScreenPaths.CollectionItemOf(item));

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.OK), (missing.Status, annotating.Status, curating.Status));
        Assert.Equal(WithoutAddress(missing.Page), WithoutAddress(annotating.Page));
        Assert.Contains($"<h1>Item {item}</h1>", curating.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task ItemOfAnotherDomainAnswersNotFound()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var (item, _) = await world.ItemAsync();

        var ofTheFirst = await world.GetAsync(ScreenPaths.CollectionItemOf(item), world.Other);
        var itsText = await world.GetAsync($"{ScreenPaths.CollectionItemOf(item)}?versao=pseudonimizada", world.Other);
        var none = await world.GetAsync(ScreenPaths.CollectionItemOf(item + 1000), world.Other);
        var notAnItem = await world.GetAsync(ScreenPaths.CollectionItemOf(0), world.Other);

        Assert.All(new[] { ofTheFirst, itsText, none, notAnItem }, reply => Assert.Equal(HttpStatusCode.NotFound, reply.Status));
        Assert.Equal(WithoutAddress(none.Page), WithoutAddress(ofTheFirst.Page));
        Assert.Equal(WithoutAddress(none.Page), WithoutAddress(itsText.Page));
        Assert.Equal("0", await world.ScalarAsync(Readings));
    }

    [DatabaseFact]
    public async Task ItemOffersOnlyTheVersionsCurationReaches()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var (item, _) = await world.ItemAsync();

        var facts = await world.GetAsync(ScreenPaths.CollectionItemOf(item));
        var sanitized = await world.GetAsync($"{ScreenPaths.CollectionItemOf(item)}?versao=sanitizada");
        var raw = await world.GetAsync($"{ScreenPaths.CollectionItemOf(item)}?versao=bruta");
        var map = await world.GetAsync($"{ScreenPaths.CollectionItemOf(item)}?versao=mapa");

        Assert.Equal([HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound], [sanitized.Status, raw.Status, map.Status]);
        Assert.Equal(["pseudonimizada"], OfferedVersions().Matches(facts.Page).Select(found => found.Groups[1].Value));
        Assert.DoesNotContain("zqx-bruto", raw.Page + sanitized.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqx-limpo", raw.Page + sanitized.Page, StringComparison.Ordinal);
        Assert.Equal("0", await world.ScalarAsync(Readings));
    }

    [DatabaseFact]
    public async Task ItemFactsReadNoText()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var (item, marker) = await world.ItemAsync();

        var facts = await world.GetAsync(ScreenPaths.CollectionItemOf(item));

        Assert.Equal(HttpStatusCode.OK, facts.Status);
        Assert.Contains($"href=\"{ScreenPaths.BatchOf(1)}\"", facts.Page, StringComparison.Ordinal);
        Assert.Contains("Esta leitura fica registrada com a finalidade da sua concessão.", facts.Page, StringComparison.Ordinal);
        Assert.Contains("Abrir o texto", facts.Page, StringComparison.Ordinal);
        Assert.DoesNotContain(marker, facts.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqx-bruto", facts.Page, StringComparison.Ordinal);
        Assert.Equal("0", await world.ScalarAsync(Readings));
    }

    [DatabaseFact]
    public async Task TextResponseIsNotCached()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var (item, marker) = await world.ItemAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"{ScreenPaths.CollectionItemOf(item)}?versao=pseudonimizada", UriKind.Relative));
        request.Headers.Accept.ParseAdd(SampleReviewWorld.Browser);

        using var response = await world.Host.SendAsync(request, world.Host.Sessions.Open(world.Curator), encrypted: true, Token);
        var page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Token));

        Assert.Equal((HttpStatusCode.OK, "no-store"), (response.StatusCode, response.Headers.CacheControl?.ToString()));
        Assert.Contains($"zqx {marker} zqx", page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqx-bruto", page, StringComparison.Ordinal);
        Assert.StartsWith(
            $"item_text|{item}|pseudonymized_text_read|content_read|concessao/",
            await world.ScalarAsync(ReversalScreensWorld.LastEvent),
            StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task EmptiedItemSaysWhenAndWhyWithoutText()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var (item, marker) = await world.ItemAsync();
        var emptied = await ItemEmptyingDesk.On(world.Submissions.DataSource).EmptyAsync(
            world.Curator, new ItemEmptyingDesk.EmptyingRequest(1, item, EmptyingMotive.RemovalRequestedBySubject, "PROT-2026/0612"), Token);
        Assert.Equal(EmptyingOutcome.Emptied, emptied.Outcome);

        var facts = await world.GetAsync(ScreenPaths.CollectionItemOf(item));
        var asked = await world.GetAsync($"{ScreenPaths.CollectionItemOf(item)}?versao=pseudonimizada");

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (facts.Status, asked.Status));
        Assert.All(new[] { facts.Page, asked.Page }, page =>
        {
            Assert.Contains("Esvaziado</span>", page, StringComparison.Ordinal);
            Assert.Contains("<dt>Esvaziado em</dt>", page, StringComparison.Ordinal);
            Assert.Contains("Pedido de remoção da pessoa de quem o conteúdo fala", page, StringComparison.Ordinal);
            Assert.Contains("Nenhum: o item foi esvaziado e o texto não existe mais.", page, StringComparison.Ordinal);
            Assert.DoesNotContain("Abrir o texto", page, StringComparison.Ordinal);
            Assert.DoesNotContain(marker, page, StringComparison.Ordinal);
        });
        Assert.Equal("0", await world.ScalarAsync(Readings));
    }

    /// <summary>The page with the address the domain selector sends back to, which is the one the person asked and says nothing of the route.</summary>
    private static string WithoutAddress(string page) => AddressOfTheSelector().Replace(page, string.Empty);

    [GeneratedRegex("action=\"[^\"]*\"", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex AddressOfTheSelector();

    [GeneratedRegex("name=\"versao\"[^>]*value=\"([^\"]*)\"", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex OfferedVersions();
}
