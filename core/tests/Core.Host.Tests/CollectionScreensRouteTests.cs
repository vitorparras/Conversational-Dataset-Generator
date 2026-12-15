using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Core.Host.Endpoints;
using Core.Host.Operators;
using Core.Host.Screens;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Domains;
using Core.Persistence.Ingestion;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Sessions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace Core.Host.Tests;

/// <summary>
/// The screen of the stock (issue 611) behind the real gates, over a database of its own with two domains and one item in the first: only the curation of the domain of work reaches it, the
/// list is of that domain alone (CA-1), the filter and the page live in the address and the server cuts them (CA-2), the item emptied is marked (CA-4), and an empty list says why.
/// </summary>
[Trait("Category", "Database")]
public sealed partial class CollectionScreensRouteTests
{
    private const string Browser = "text/html,application/xhtml+xml;q=0.9,*/*;q=0.8";
    private const string Missing = "/zqx-nao-existe-6110";
    private const string First = "zqx-domain-a";
    private const string Second = "zqx-domain-b";
    private const string ItemRow = "Item 1</a></th>";
    private const string NoneFiltered = "Nenhum item com esse filtro.";
    private const string Events = "SELECT count(*)::text FROM public.custody_event";

    private const string InTheSecond = $"{ScreenPaths.Collection}?{DomainPicker.Field}={Second}";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task CollectionRequiresCurationOfTheDomain()
    {
        await using var world = await EmptyingWorld.CreateAsync();
        await using var host = await StartAsync(world);
        var annotator = host.Sessions.Open(world.Annotator);
        var curatorOfTheSecond = host.Sessions.Open(world.CuratorOfTheOtherDomain);

        var (missingStatus, missingBody) = await AnswerOfAsync(host, Missing, annotator);
        var (annotating, annotatingBody) = await AnswerOfAsync(host, ScreenPaths.Collection, annotator);
        var (annotatingTheFirst, annotatingTheFirstBody) = await AnswerOfAsync(host, $"{ScreenPaths.Collection}?{DomainPicker.Field}={First}", curatorOfTheSecond);
        var (curatingTheSecond, _) = await AnswerOfAsync(host, $"{ScreenPaths.Collection}?{DomainPicker.Field}={Second}", curatorOfTheSecond);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.OK), (missingStatus, annotating, annotatingTheFirst, curatingTheSecond));
        Assert.Equal(WithoutAddress(missingBody), WithoutAddress(annotatingBody));
        Assert.Equal(WithoutAddress(missingBody), WithoutAddress(annotatingTheFirstBody));
    }

    // The item asked by its address is the screen of the item (#612), which brings the route; here the domain of work hides the item from the list and from the filter of its batch.
    [DatabaseFact]
    public async Task CollectionWithoutGrantInTheDomainIsEmptyAndItsBatchAnswersAsOneThatDoesNotExist()
    {
        await using var world = await EmptyingWorld.CreateAsync();
        await using var host = await StartAsync(world);
        await using var ungranted = await StartAsync(world, new NoGrants());

        var withoutGrant = await PageAsync(ungranted, ScreenPaths.Collection, world.Curator);
        var otherDomain = await PageAsync(host, $"{ScreenPaths.Collection}?{DomainPicker.Field}={Second}", world.Curator);
        var itsBatch = await PageAsync(host, $"{InTheSecond}&lote=1", world.CuratorOfTheOtherDomain);
        var noBatch = await PageAsync(host, $"{InTheSecond}&lote=999", world.CuratorOfTheOtherDomain);

        Assert.Contains("Você não tem concessão em nenhum domínio.", withoutGrant, StringComparison.Ordinal);
        Assert.DoesNotContain("<form class=\"filter\"", withoutGrant, StringComparison.Ordinal);
        Assert.All(new[] { withoutGrant, otherDomain, itsBatch }, page => Assert.DoesNotContain(ItemRow, page, StringComparison.Ordinal));
        Assert.Contains("Nenhum item neste domínio.", otherDomain, StringComparison.Ordinal);
        Assert.Contains(NoneFiltered, itsBatch, StringComparison.Ordinal);
        Assert.Equal(WithoutBatch(noBatch), WithoutBatch(itsBatch));
    }

    [DatabaseFact]
    public async Task FiltersLiveInTheAddressAndTheServerPages()
    {
        await using var world = await EmptyingWorld.CreateAsync();
        await using var host = await StartAsync(world);

        var all = await PageAsync(host, ScreenPaths.Collection, world.Curator);
        var ofTheBatch = await PageAsync(host, $"{ScreenPaths.Collection}?lote=1&condicao=com-texto", world.Curator);
        var emptiedOnly = await PageAsync(host, $"{ScreenPaths.Collection}?condicao=esvaziado", world.Curator);
        var notABatch = await PageAsync(host, $"{ScreenPaths.Collection}?lote=zqx", world.Curator);
        var secondPage = await PageAsync(host, $"{ScreenPaths.Collection}?lote=1&pagina=2", world.Curator);

        Assert.Contains(ItemRow, all, StringComparison.Ordinal);
        Assert.Contains($"<a href=\"{ScreenPaths.CollectionItemOf(EmptyingWorld.Item)}\">Item 1</a>", all, StringComparison.Ordinal);
        Assert.Contains(ItemRow, ofTheBatch, StringComparison.Ordinal);
        Assert.Contains("<option value=\"com-texto\" selected", ofTheBatch, StringComparison.Ordinal);
        Assert.DoesNotContain(ItemRow, emptiedOnly, StringComparison.Ordinal);
        Assert.Contains(NoneFiltered, emptiedOnly, StringComparison.Ordinal);
        Assert.Contains(CollectionScreen.NotABatch, notABatch, StringComparison.Ordinal);
        Assert.Contains(ItemRow, notABatch, StringComparison.Ordinal);
        Assert.Contains(ItemRow, secondPage, StringComparison.Ordinal);
        Assert.DoesNotContain("rel=\"prev\"", secondPage, StringComparison.Ordinal);
        Assert.DoesNotContain("rel=\"next\"", all, StringComparison.Ordinal);
        Assert.Contains("<p class=\"status\">1 item em 1 lote</p>", all, StringComparison.Ordinal);
        Assert.Contains("autocomplete=\"off\"", all, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task APageHoldsFiftyItemsAndTheNextOneTheRest()
    {
        await using var world = await EmptyingWorld.CreateAsync();
        await world.AddItemsAsync(CollectionScreen.Size);
        await using var host = await StartAsync(world);

        var first = await PageAsync(host, ScreenPaths.Collection, world.Curator);
        var second = await PageAsync(host, $"{ScreenPaths.Collection}?pagina=2", world.Curator);
        var beyond = await PageAsync(host, $"{ScreenPaths.Collection}?pagina=3", world.Curator);

        Assert.Equal((50, 1), (ItemHeader().Count(first), ItemHeader().Count(second)));
        Assert.Contains("Item 51</a></th>", first, StringComparison.Ordinal);
        Assert.Contains(ItemRow, second, StringComparison.Ordinal);
        Assert.Contains("href=\"?pagina=2\" rel=\"next\"", first, StringComparison.Ordinal);
        Assert.Contains("<a class=\"skip-link\" href=\"#paginas\">Ir para as páginas</a>", first, StringComparison.Ordinal);
        Assert.DoesNotContain("rel=\"next\"", second, StringComparison.Ordinal);
        Assert.Contains(ItemRow, beyond, StringComparison.Ordinal);
        Assert.Contains("Página 2 de 2, 50 por página", beyond, StringComparison.Ordinal);
        Assert.Contains("<p class=\"status\">51 itens em 1 lote</p>", first, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task FormFilterKeepsOnlyTheItemsOfThatForm()
    {
        await using var world = await EmptyingWorld.CreateAsync();
        await world.RunAsOwnerAsync("SELECT set_config('app.actor', 'system:copy', true), set_config('app.domain', '1', true)", "UPDATE content.item_listing SET accommodated_into = 'comment'");
        await using var host = await StartAsync(world);

        var comments = await PageAsync(host, $"{ScreenPaths.Collection}?forma=comentario", world.Curator);
        var conversations = await PageAsync(host, $"{ScreenPaths.Collection}?forma=conversa", world.Curator);

        Assert.Contains(ItemRow, comments, StringComparison.Ordinal);
        Assert.Contains("<option value=\"comentario\" selected", comments, StringComparison.Ordinal);
        Assert.Contains(NoneFiltered, conversations, StringComparison.Ordinal);
        Assert.Contains("Filtrar (filtro em uso)", conversations, StringComparison.Ordinal);
    }

    // The origin filters by what the submission said of it (P26): the item of the batch whose origin was declared, the item of the one said unknown, and never the one of a batch no submission opened.
    [DatabaseFact]
    public async Task CollectionFiltersByDeclaredOrUnknownOrigin()
    {
        await using var world = await EmptyingWorld.CreateAsync();
        await world.AddItemsAsync(1, await SubmittedBatchAsync(world, "declared", world.Auditor));
        await world.AddItemsAsync(1, await SubmittedBatchAsync(world, "unknown", world.Auditor));
        await using var host = await StartAsync(world);

        var declared = await PageAsync(host, $"{ScreenPaths.Collection}?origem=declarada", world.Curator);
        var unknown = await PageAsync(host, $"{ScreenPaths.Collection}?origem=desconhecida", world.Curator);
        var any = await PageAsync(host, $"{ScreenPaths.Collection}?origem=zqx", world.Curator);

        Assert.Equal(["2"], Items(declared));
        Assert.Contains("<option value=\"declarada\" selected", declared, StringComparison.Ordinal);
        Assert.Contains("Filtrar (filtro em uso)", declared, StringComparison.Ordinal);
        Assert.Equal(["3"], Items(unknown));
        Assert.Equal(["3", "2", "1"], Items(any));
    }

    // Who submitted is offered by name, among the people who submitted an accepted batch of the domain, and filters to the items of the batches that person submitted.
    [DatabaseFact]
    public async Task CollectionFiltersBySubmitter()
    {
        await using var world = await EmptyingWorld.CreateAsync();
        await world.AddItemsAsync(1, await SubmittedBatchAsync(world, "declared", world.Auditor));
        await world.AddItemsAsync(1, await SubmittedBatchAsync(world, "unknown", world.CuratorOfTheOtherDomain));
        // Who submitted only to another domain, or only a batch not accepted, is not offered.
        _ = await SubmittedBatchAsync(world, "declared", world.Curator, domain: 2);
        _ = await SubmittedBatchAsync(world, "declared", world.Curator, state: "open");
        await using var host = await StartAsync(world);

        var byAuditor = await PageAsync(host, $"{ScreenPaths.Collection}?enviado-por={world.Auditor}", world.Curator);
        var byOther = await PageAsync(host, $"{ScreenPaths.Collection}?enviado-por={world.CuratorOfTheOtherDomain}", world.Curator);
        var byNobody = await PageAsync(host, $"{ScreenPaths.Collection}?enviado-por={world.Curator}", world.Curator);

        Assert.Equal(["2"], Items(byAuditor));
        Assert.Contains($"<option value=\"{world.Auditor}\" selected", byAuditor, StringComparison.Ordinal);
        Assert.Contains(">zqx-auditor</option>", byAuditor, StringComparison.Ordinal);
        Assert.Contains($"<option value=\"{world.CuratorOfTheOtherDomain}\">zqx-curator-b</option>", byAuditor, StringComparison.Ordinal);
        Assert.Equal(["3"], Items(byOther));
        Assert.Empty(Items(byNobody));
        Assert.Contains(NoneFiltered, byNobody, StringComparison.Ordinal);
        Assert.DoesNotContain(">zqx-curator</option>", byNobody, StringComparison.Ordinal);
    }

    // Filtering by origin reads only the state of the batch: no text of the item reaches the page, and the chain records no reading of anything.
    [DatabaseFact]
    public async Task OriginFilterOpensNoText()
    {
        await using var world = await EmptyingWorld.CreateAsync();
        await world.AddItemsAsync(1, await SubmittedBatchAsync(world, "declared", world.Auditor), pseudonymized: "zqx-trecho-1330");
        await using var host = await StartAsync(world);
        var before = await world.StoredAsync(Events);

        var page = await PageAsync(host, $"{ScreenPaths.Collection}?origem=declarada&enviado-por={world.Auditor}", world.Curator);

        Assert.Equal(["2"], Items(page));
        Assert.DoesNotContain("zqx-trecho-1330", page, StringComparison.Ordinal);
        Assert.Equal(before, await world.StoredAsync(Events));
    }

    // CA-3 of #611 on the screen: an item whose pseudonymized text carries a marker is listed, and the marker is nowhere on the page.
    [DatabaseFact]
    public async Task ListedItemBringsNoPassageOfItsText()
    {
        await using var world = await EmptyingWorld.CreateAsync();
        await world.AddItemsAsync(1, pseudonymized: "zqx-trecho-6113");
        await using var host = await StartAsync(world);

        var page = await PageAsync(host, ScreenPaths.Collection, world.Curator);

        Assert.Contains("Item 2</a></th>", page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqx-trecho-6113", page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task EmptiedItemIsMarked()
    {
        await using var world = await EmptyingWorld.CreateAsync();
        await using var host = await StartAsync(world);
        var held = await PageAsync(host, ScreenPaths.Collection, world.Curator);
        Assert.Equal(EmptyingOutcome.Emptied, (await world.EmptyAsync(world.Curator, EmptyingMotive.ContractRequirement, "PROT-2026/0611")).Outcome);

        var emptied = await PageAsync(host, ScreenPaths.Collection, world.Curator);
        var filtered = await PageAsync(host, $"{ScreenPaths.Collection}?condicao=esvaziado", world.Curator);

        Assert.Contains("Com texto</span>", held, StringComparison.Ordinal);
        Assert.Contains(ItemRow, emptied, StringComparison.Ordinal);
        Assert.Contains("Esvaziado</span>", emptied, StringComparison.Ordinal);
        Assert.DoesNotContain("Com texto</span>", emptied, StringComparison.Ordinal);
        Assert.Contains(ItemRow, filtered, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task EmptyCollectionSaysWhyAndWhatToDo()
    {
        await using var world = await EmptyingWorld.CreateAsync();
        await using var host = await StartAsync(world);

        var page = await PageAsync(host, InTheSecond, world.CuratorOfTheOtherDomain);

        Assert.Contains("<h1>Acervo de zqx-domain-b</h1>", page, StringComparison.Ordinal);
        Assert.Contains("Nenhum item neste domínio.", page, StringComparison.Ordinal);
        Assert.Contains("Os itens chegam pelos lotes.", page, StringComparison.Ordinal);
        Assert.DoesNotContain("<table", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithNoDatabaseDeclaredTheHostSaysItCannot()
    {
        await using var host = await SessionedHost.StartAsync(services => services, CollectionScreensEndpoint.Map, Token);

        using var listed = await host.GetAsync(ScreenPaths.Collection, host.Sessions.Open(7), encrypted: true, Token);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, listed.StatusCode);
    }

    // A batch, accepted in the first domain unless told otherwise, as a submission opens one, with its receipt of a digest its own (one accepted digest per domain) and the state of its origin, seeded by the owner outside the system as the batch of the world is.
    private static async Task<long> SubmittedBatchAsync(EmptyingWorld world, string origin, long person, int domain = 1, string state = "accepted")
    {
        await world.RunAsOwnerAsync(
            "ALTER TABLE content.ingestion_batch DISABLE TRIGGER batch_is_born_open",
            "ALTER TABLE content.ingestion_batch DISABLE TRIGGER batch_open_needs_event",
            $"SELECT set_config('app.actor', 'system:copy', true), set_config('app.domain', '{domain}', true)",
            "INSERT INTO content.ingestion_batch (domain_id, state, opened_by, condition, closed_at, submission, received_bytes, received_digest, origin_state) "
            + $"SELECT {domain}, '{state}', {person}, 'restrita', CASE WHEN '{state}' = 'open' THEN NULL ELSE now() END, md5(random()::text), 1, encode(sha256(random()::text::bytea), 'hex'), '{origin}'",
            "ALTER TABLE content.ingestion_batch ENABLE ALWAYS TRIGGER batch_is_born_open",
            "ALTER TABLE content.ingestion_batch ENABLE ALWAYS TRIGGER batch_open_needs_event");
        // The owner reads the batches through the row policy, which hides them with no domain declared; the sequence says which was the last.
        return long.Parse((await world.StoredAsync("SELECT pg_sequence_last_value(pg_get_serial_sequence('content.ingestion_batch', 'id'))::text")).Single(), CultureInfo.InvariantCulture);
    }

    // The numbers of the items listed, in the order of the list.
    private static string[] Items(string page) => [.. ListedItem().Matches(page).Select(found => found.Groups[1].Value)];

    private static Task<SessionedHost> StartAsync(EmptyingWorld world, DomainGrants? grants = null) =>
        SessionedHost.StartAsync(
            services => services
                .AddSingleton(new ServiceCollection().AddSingleton(world.Source).BuildServiceProvider())
                .AddSingleton(provider => new OperatorAdministration(
                    new PersonRegistry(world.Source), new PersonCredentials(world.Source, new PasswordDerivation(1)), provider.GetRequiredService<SessionStore>(), new PersonNotices(world.Source)))
                .AddSingleton(grants ?? new RegisteredDomainGrants(world.Source))
                .AddSingleton(new ItemListing(world.Source)).AddSingleton(new PersonRegistry(world.Source))
                .AddSingleton(new DomainListing(world.Source)),
            routes =>
            {
                ScreenGate.Use((IApplicationBuilder)routes);
                CollectionScreensEndpoint.Map(routes);
            },
            Token);

    private static async Task<string> PageAsync(SessionedHost host, string route, long person)
    {
        var (status, body) = await AnswerOfAsync(host, route, host.Sessions.Open(person));
        Assert.Equal(HttpStatusCode.OK, status);
        return WebUtility.HtmlDecode(System.Text.Encoding.UTF8.GetString(body));
    }

    private static async Task<(HttpStatusCode Status, byte[] Body)> AnswerOfAsync(SessionedHost host, string route, string session)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(route, UriKind.Relative));
        request.Headers.Accept.ParseAdd(Browser);
        using var response = await host.SendAsync(request, session, encrypted: true, Token);
        return (response.StatusCode, await response.Content.ReadAsByteArrayAsync(Token));
    }

    /// <summary>The page with the address the domain selector sends back to, which is the one the person asked and says nothing of the route.</summary>
    private static string WithoutAddress(byte[] page) => AddressOfTheSelector().Replace(System.Text.Encoding.UTF8.GetString(page), string.Empty);

    /// <summary>The page without what echoes the batch typed: the field and the addresses that keep it.</summary>
    private static string WithoutBatch(string page) => TypedBatch().Replace(AddressOfTheSelector().Replace(page, string.Empty), string.Empty);

    [GeneratedRegex("action=\"[^\"]*\"", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex AddressOfTheSelector();

    [GeneratedRegex("role=\"rowheader\"><a href=\"/acervo/itens/[0-9]+\">Item", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ItemHeader();

    [GeneratedRegex("rowheader\"><a href=\"/acervo/itens/[0-9]+\">Item\u00A0([0-9]+)</a>", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ListedItem();

    [GeneratedRegex("(value=\"|lote=)(1|999)", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TypedBatch();

    /// <summary>A source of grants that grants nothing to anyone.</summary>
    internal sealed class NoGrants : DomainGrants
    {
        internal override Task<IEnumerable<string>> GrantedToAsync(long entered, CancellationToken cancellationToken) => Task.FromResult(None);
    }
}
