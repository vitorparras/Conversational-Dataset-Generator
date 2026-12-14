using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests;

/// <summary>
/// The screen of an item of the stock behind the real gates, the real routes and the desk the root registers: only the curation of the domain of work reaches it, an item of
/// another domain answers as one that does not exist, with the refusal and who asked in the chain, the facts read no text, the pseudonymized text opens only by the form the
/// button posts, never by opening an address, and is never kept by the browser, and an item emptied says when and why, with no text, and an item withheld opens no text.
/// </summary>
[Trait("Category", "Database")]
public sealed partial class ItemScreenRouteTests
{
    private const string Missing = "/zqx-nao-existe-6120";

    /// <summary>The steps of the reading of a text, of which the facts write none.</summary>
    private const string Readings =
        "SELECT count(*)::text FROM public.custody_event WHERE step IN ('raw_text_read', 'sanitized_text_read', 'pseudonymized_text_read', 'occurrences_read', 'origin_read')";

    /// <summary>The refusals the chain kept, as <c>actor|item kind|item|reason|reference</c>.</summary>
    private const string Refusals =
        "SELECT coalesce(string_agg(concat_ws('|', actor_person_id, item_kind, item_id, reason, reference), ',' ORDER BY sequence), '') FROM public.custody_event WHERE step = 'access_refused'";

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
        var itsText = await world.PostAsync(ScreenPaths.CollectionItemOf(item), Opening(ItemScreen.OpenVersion), world.Other);
        var none = await world.GetAsync(ScreenPaths.CollectionItemOf(item + 1000), world.Other);
        var notAnItem = await world.GetAsync(ScreenPaths.CollectionItemOf(0), world.Other);
        var noneOfItsOwn = await world.GetAsync(ScreenPaths.CollectionItemOf(item + 1000));

        Assert.All(new[] { ofTheFirst, itsText, none, notAnItem, noneOfItsOwn }, reply => Assert.Equal(HttpStatusCode.NotFound, reply.Status));
        Assert.Equal(WithoutAddress(none.Page), WithoutAddress(ofTheFirst.Page));
        Assert.Equal(WithoutAddress(none.Page), WithoutAddress(itsText.Page));
        Assert.Equal("0", await world.ScalarAsync(Readings));
    }

    [DatabaseFact]
    public async Task ExpiredGrantItemAttemptAtTheItemAddressIsRecordedWithWho()
    {
        await using var world = await ReversalScreensWorld.StartAsync(refusals: true);
        var (item, _) = await world.ItemAsync();
        var own = await world.GetAsync(ScreenPaths.CollectionItemOf(item));
        // The gate of the world still lets the curator in; the grant the database holds is the one that ended, and it alone makes the same address answer otherwise.
        // A grant is never changed: only the superuser sets that rule aside, for the one statement, to put its term in the past.
        await world.Submissions.Database.ExecuteAsSuperuserAsync(
            "ALTER TABLE public.domain_grant DISABLE TRIGGER domain_grant_only_revoked; "
            + $"UPDATE public.domain_grant SET granted_at = now() - interval '2 days', expires_at = now() - interval '1 day' WHERE person_id = {world.Curator} AND domain_id = {SubmissionWorld.Domain}; "
            + "ALTER TABLE public.domain_grant ENABLE ALWAYS TRIGGER domain_grant_only_revoked");

        var expired = await world.GetAsync(ScreenPaths.CollectionItemOf(item));

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.NotFound), (own.Status, expired.Status));
        Assert.Equal($"{world.Curator}|person|{world.Curator}|route_not_reached|acervo/itens/id", await world.ScalarAsync(Refusals));
        Assert.Equal("0", await world.ScalarAsync(Readings));
    }

    // An item of a batch of the domain not accepted yet is not in the stock the domain of work shows: it answers as one that does not exist, and the refusal goes to the chain.
    [DatabaseFact]
    public async Task ItemOfABatchNotAcceptedAnswersNotFoundAndIsRecordedWithWho()
    {
        await using var world = await ReversalScreensWorld.StartAsync(refusals: true);
        var item = await world.ItemOfAnOpenBatchAsync();

        var asked = await world.GetAsync(ScreenPaths.CollectionItemOf(item));

        Assert.Equal(HttpStatusCode.NotFound, asked.Status);
        Assert.Equal($"{world.Curator}|person|{world.Curator}|route_not_reached|acervo/itens/id", await world.ScalarAsync(Refusals));
        Assert.Equal("0", await world.ScalarAsync(Readings));
    }

    // A number that is no item at all is recorded as the item of another domain is, since telling them apart would read the other domains.
    [DatabaseFact]
    public async Task NumberOfNoItemAnswersNotFoundAndIsRecordedWithWho()
    {
        await using var world = await ReversalScreensWorld.StartAsync(refusals: true);
        var (item, _) = await world.ItemAsync();

        var asked = await world.GetAsync(ScreenPaths.CollectionItemOf(item + 1000));

        Assert.Equal(HttpStatusCode.NotFound, asked.Status);
        Assert.Equal($"{world.Curator}|person|{world.Curator}|route_not_reached|acervo/itens/id", await world.ScalarAsync(Refusals));
        Assert.Equal("0", await world.ScalarAsync(Readings));
    }

    // The gate and the facts let the curator through; the grant ended right after, before the text: the item answers as the review does, with 403, the same notice and no reading.
    [DatabaseFact]
    public async Task ItemWhoseGrantEndsBetweenTheGateAndTheReadingIsForbiddenAndReadsNoText()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var (item, marker) = await world.ItemAsync();
        world.BeforeTheNextKey(() => world.Submissions.Database.RunAsOwnerAsync(
            $"UPDATE public.domain_grant SET revoked_at = now() WHERE person_id = {world.Curator} AND domain_id = {SubmissionWorld.Domain}"));

        var refused = await world.PostAsync(ScreenPaths.CollectionItemOf(item), Opening(ItemScreen.OpenVersion));

        Assert.Equal(HttpStatusCode.Forbidden, refused.Status);
        Assert.Contains($"<title>{WithoutGrantScreen.Title}", refused.Page, StringComparison.Ordinal);
        Assert.Contains(WithoutGrantScreen.Explained, refused.Page, StringComparison.Ordinal);
        Assert.DoesNotContain(marker, refused.Page, StringComparison.Ordinal);
        Assert.Equal("0", await world.ScalarAsync(Readings));
    }

    [DatabaseFact]
    public async Task ItemOffersOnlyTheVersionsCurationReaches()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var (item, _) = await world.ItemAsync();

        var facts = await world.GetAsync(ScreenPaths.CollectionItemOf(item));
        var sanitized = await world.PostAsync(ScreenPaths.CollectionItemOf(item), Opening("sanitizada"));
        var raw = await world.PostAsync(ScreenPaths.CollectionItemOf(item), Opening("bruta"));
        var map = await world.PostAsync(ScreenPaths.CollectionItemOf(item), Opening("mapa"));
        var none = await world.PostAsync(ScreenPaths.CollectionItemOf(item), new Dictionary<string, string>(StringComparer.Ordinal));

        Assert.Equal([HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound], [sanitized.Status, raw.Status, map.Status, none.Status]);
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
        Assert.Matches(Origin(), facts.Page);
        Assert.Contains("Abrir o texto fica registrado com a finalidade da sua concessão.", facts.Page, StringComparison.Ordinal);
        Assert.Contains($"id=\"{ActiveDomain.Field}\" name=\"{ActiveDomain.Field}\" value=\"{SubmissionWorld.NameOf(SubmissionWorld.Domain)}\"", facts.Page, StringComparison.Ordinal);
        Assert.Contains($"method=\"post\" action=\"{ScreenPaths.CollectionItemOf(item)}#{ItemScreen.TextAnchor}\"", facts.Page, StringComparison.Ordinal);
        Assert.Contains($"value=\"{ItemScreen.OpenVersion}\"", facts.Page, StringComparison.Ordinal);
        Assert.DoesNotContain(marker, facts.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqx-bruto", facts.Page, StringComparison.Ordinal);
        Assert.Equal("0", await world.ScalarAsync(Readings));
    }

    [DatabaseFact]
    public async Task OpeningTheAddressOfTheTextReadsNothing()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var (item, marker) = await world.ItemAsync();

        var opened = await world.GetAsync($"{ScreenPaths.CollectionItemOf(item)}?versao={ItemScreen.OpenVersion}");

        Assert.Equal(HttpStatusCode.NotFound, opened.Status);
        Assert.DoesNotContain(marker, opened.Page, StringComparison.Ordinal);
        Assert.Equal("0", await world.ScalarAsync(Readings));
    }

    [DatabaseFact]
    public async Task TextOpenedTakesTheFocusAndNamesTheTermOfTheGrant()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var (item, marker) = await world.ItemAsync();
        // A grant of the other domain, in force and ending first, is not the one the reading was recorded under.
        await world.Submissions.Database.RunAsOwnerAsync(
            "INSERT INTO public.domain_grant (person_id, domain_id, expires_at, purpose, term_reference, function_name) "
            + $"VALUES ({world.Curator}, {SubmissionWorld.OtherDomain}, now() + interval '1 day', 'zqx-finalidade: os testes', 'zqx-termo/outro', 'Curadoria do acervo')");

        var opened = await world.PostAsync(ScreenPaths.CollectionItemOf(item), Opening(ItemScreen.OpenVersion));

        Assert.Equal(HttpStatusCode.OK, opened.Status);
        Assert.Contains("Aviso:</span> esta leitura ficou registrada com a finalidade da sua concessão, zqx-termo/1.", opened.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqx-termo/outro", opened.Page, StringComparison.Ordinal);
        Assert.Matches(FocusedText(), opened.Page);
        Assert.Contains($"zqx {marker} zqx", opened.Page, StringComparison.Ordinal);
        Assert.DoesNotContain(ItemScreen.ReadNote, opened.Page, StringComparison.Ordinal);
    }

    // A reload of the page of the text posts the same form again: it answers 409 with the facts and the button, reads nothing, and the button posts the readings the chain holds.
    [DatabaseFact]
    public async Task TextPostedAgainFromTheSamePageReadsNothingAndOffersTheButtonAgain()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var (item, marker) = await world.ItemAsync();
        var first = await world.PostAsync(ScreenPaths.CollectionItemOf(item), Opening(ItemScreen.OpenVersion));

        var again = await world.PostAsync(ScreenPaths.CollectionItemOf(item), Opening(ItemScreen.OpenVersion));
        var unseen = await world.PostAsync(ScreenPaths.CollectionItemOf(item), new Dictionary<string, string>(StringComparer.Ordinal) { [ItemScreen.VersionKey] = ItemScreen.OpenVersion });
        var anew = await world.PostAsync(ScreenPaths.CollectionItemOf(item), Opening(ItemScreen.OpenVersion, seen: 1));

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.Conflict, HttpStatusCode.Conflict, HttpStatusCode.OK), (first.Status, again.Status, unseen.Status, anew.Status));
        Assert.All(new[] { again.Page, unseen.Page }, page =>
        {
            Assert.Contains(ItemScreen.RepeatedNote, page, StringComparison.Ordinal);
            Assert.Contains($"<h1>Item {item}</h1>", page, StringComparison.Ordinal);
            Assert.Contains($"name=\"{ItemScreen.SeenKey}\" value=\"1\"", page, StringComparison.Ordinal);
            Assert.Contains($"value=\"{ItemScreen.OpenVersion}\"", page, StringComparison.Ordinal);
            Assert.DoesNotContain(marker, page, StringComparison.Ordinal);
        });
        Assert.Contains($"zqx {marker} zqx", anew.Page, StringComparison.Ordinal);
        Assert.Equal("2", await world.ScalarAsync(Readings));
    }

    [DatabaseFact]
    public async Task TextResponseIsNotCached()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var (item, marker) = await world.ItemAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(ScreenPaths.CollectionItemOf(item), UriKind.Relative))
        {
            Content = new FormUrlEncodedContent(Opening(ItemScreen.OpenVersion)),
        };
        request.Headers.Accept.ParseAdd(SampleReviewWorld.Browser);

        using var response = await world.Host.SendAsync(request, world.Host.Sessions.Open(world.Curator), encrypted: true, Token);
        var page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Token));

        Assert.Equal((HttpStatusCode.OK, "no-store"), (response.StatusCode, response.Headers.CacheControl?.ToString()));
        Assert.Contains($"zqx {marker} zqx", page, StringComparison.Ordinal);
        Assert.Contains(ItemScreen.ReadDone, page, StringComparison.Ordinal);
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
        var asked = await world.PostAsync(ScreenPaths.CollectionItemOf(item), Opening(ItemScreen.OpenVersion));

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (facts.Status, asked.Status));
        Assert.All(new[] { facts.Page, asked.Page }, page =>
        {
            Assert.Contains("Esvaziado</span>", page, StringComparison.Ordinal);
            Assert.Contains("<dt>Esvaziado em</dt>", page, StringComparison.Ordinal);
            Assert.Contains("Pedido de remoção da pessoa de quem o conteúdo fala", page, StringComparison.Ordinal);
            Assert.Contains(ItemScreen.NoText, page, StringComparison.Ordinal);
            Assert.DoesNotContain($"value=\"{ItemScreen.OpenVersion}\"", page, StringComparison.Ordinal);
            Assert.DoesNotContain(marker, page, StringComparison.Ordinal);
        });
        Assert.Equal("0", await world.ScalarAsync(Readings));
    }

    [DatabaseFact]
    public async Task WithheldItemOpensNoText()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var (item, marker) = await world.ItemAsync();
        _ = await world.ScalarAsync(
            $"WITH map AS (UPDATE content.reversal_map SET entries = entries WHERE item_id = {item}) UPDATE content.item_text SET pseudonymized_text = pseudonymized_text WHERE id = {item}");

        var asked = await world.PostAsync(ScreenPaths.CollectionItemOf(item), Opening(ItemScreen.OpenVersion));

        Assert.Equal(HttpStatusCode.OK, asked.Status);
        Assert.Contains(ItemScreen.WithheldNote, asked.Page, StringComparison.Ordinal);
        Assert.DoesNotContain(marker, asked.Page, StringComparison.Ordinal);
        Assert.Equal("0", await world.ScalarAsync(Readings));
    }

    /// <summary>The form the button of the screen posts, asking the version given, from a page that saw the readings given.</summary>
    private static Dictionary<string, string> Opening(string version, int seen = 0) =>
        new(StringComparer.Ordinal) { [ItemScreen.VersionKey] = version, [ItemScreen.SeenKey] = seen.ToString(CultureInfo.InvariantCulture) };

    /// <summary>The page with the address the domain selector sends back to, which is the one the person asked and says nothing of the route.</summary>
    private static string WithoutAddress(string page) => AddressOfTheSelector().Replace(page, string.Empty);

    [GeneratedRegex("action=\"[^\"]*\"", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex AddressOfTheSelector();

    [GeneratedRegex("<dt>Origem</dt>\\s*<dd>Enviado por [^<]+, em <time", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Origin();

    [GeneratedRegex("<div id=\"texto\" tabindex=\"-1\" autofocus[^>]*>\\s*<div class=\"notice", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex FocusedText();

    [GeneratedRegex("name=\"versao\"[^>]*value=\"([^\"]*)\"", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex OfferedVersions();
}
