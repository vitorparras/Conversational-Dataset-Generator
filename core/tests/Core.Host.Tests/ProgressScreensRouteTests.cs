using System.Net;
using System.Text.RegularExpressions;
using Core.Host.Endpoints;
using Core.Host.Operators;
using Core.Host.Screens;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Sessions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace Core.Host.Tests;

/// <summary>
/// The screen of the progress behind the real gates, over a database of its own with two domains and one item in the first: only the evaluation of the domain of work reaches it, it shows
/// numbers alone, a count below the limit of the domain is said too small and takes the total with it, a change below the limit keeps the numbers published, each reading goes to the chain with the grant, and without a grant the answer is the
/// one of an address that does not exist, whether the domain holds material or not.
/// </summary>
[Trait("Category", "Database")]
public sealed partial class ProgressScreensRouteTests
{
    private const string Browser = "text/html,application/xhtml+xml;q=0.9,*/*;q=0.8";
    private const string Missing = "/zqx-nao-existe-6230";
    private const string First = "zqx-domain-a";
    private const string Second = "zqx-domain-b";
    private const string Hidden = "•••" + ProgressScreen.Hidden;
    private const int Limit = 5;
    private const string MetricsEvents = "SELECT count(*)::text FROM public.custody_event WHERE step = 'metrics_read'";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task ProgressRequiresEvaluationOfTheDomain()
    {
        await using var world = await EmptyingWorld.CreateAsync();
        var evaluator = await world.EvaluatorAsync("zqx-avaliadora", EmptyingWorld.FirstDomain);
        await using var host = await StartAsync(world);

        var (missing, missingBody) = await AnswerOfAsync(host, Missing, world.Curator);
        var (curating, curatingBody) = await AnswerOfAsync(host, ScreenPaths.Progress, world.Curator);
        var (auditing, auditingBody) = await AnswerOfAsync(host, ScreenPaths.Progress, world.Auditor);
        var (_, missingToTheAuditorBody) = await AnswerOfAsync(host, Missing, world.Auditor);
        var evaluating = await PageAsync(host, ScreenPaths.Progress, evaluator);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound), (missing, curating, auditing));
        Assert.Equal(WithoutAddress(missingBody), WithoutAddress(curatingBody));
        Assert.Equal(WithoutAddress(missingToTheAuditorBody), WithoutAddress(auditingBody));
        Assert.Contains($"<h1>Andamento de {First}</h1>", evaluating, StringComparison.Ordinal);
    }

    // docs/requisitos/029-metrica-sem-texto.md: the metrics of a domain are of who holds the evaluation in it; another function in another domain neither gives nor takes that.
    [DatabaseFact]
    public async Task ArbitrationReachesNoProgressAndTheEvaluationOfTheSamePersonDoes()
    {
        await using var world = await EmptyingWorld.CreateAsync();
        var person = await world.EvaluatorAsync("zqx-arbitra", Second);
        await SeededGrants.GrantAsync(world.Database, person, First, PersonFunctions.Arbitration);
        await using var host = await StartAsync(world);

        var (missing, missingBody) = await AnswerOfAsync(host, $"{Missing}?{DomainPicker.Field}={First}", person);
        var (arbitrating, arbitratingBody) = await AnswerOfAsync(host, $"{ScreenPaths.Progress}?{DomainPicker.Field}={First}", person);
        var before = await world.StoredAsync(MetricsEvents);
        var evaluating = await PageAsync(host, $"{ScreenPaths.Progress}?{DomainPicker.Field}={Second}", person);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (missing, arbitrating));
        Assert.Equal(WithoutAddress(missingBody), WithoutAddress(arbitratingBody));
        Assert.Equal(["0"], before);
        Assert.Contains($"<h1>Andamento de {Second}</h1>", evaluating, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task MetricsWithoutGrantAreDeniedWithoutSayingIfThereIsMaterial()
    {
        await using var world = await EmptyingWorld.CreateAsync();
        var ungranted = await world.EvaluatorAsync("zqx-avaliadora-sem");
        await using var host = await StartAsync(world);
        await using var believed = await StartAsync(world, grants: new GrantsByName(First, Second));

        var (missing, missingBody) = await AnswerOfAsync(host, Missing, ungranted);
        var (noGrant, noGrantBody) = await AnswerOfAsync(host, $"{ScreenPaths.Progress}?{DomainPicker.Field}={First}", ungranted);
        var (withMaterial, withMaterialBody) = await AnswerOfAsync(believed, $"{ScreenPaths.Progress}?{DomainPicker.Field}={First}", ungranted);
        var (withoutMaterial, withoutMaterialBody) = await AnswerOfAsync(believed, $"{ScreenPaths.Progress}?{DomainPicker.Field}={Second}", ungranted);

        Assert.Equal(Enumerable.Repeat(HttpStatusCode.NotFound, 4), [missing, noGrant, withMaterial, withoutMaterial]);
        Assert.Equal(WithoutAddress(missingBody), WithoutAddress(noGrantBody));
        Assert.Equal(WithoutChoice(withoutMaterialBody), WithoutChoice(withMaterialBody));
        Assert.Equal(["0"], await world.StoredAsync(MetricsEvents));
    }

    [DatabaseFact]
    public async Task CountBelowTheLimitIsSaidTooSmall()
    {
        await using var world = await EmptyingWorld.CreateAsync();
        var evaluator = await world.EvaluatorAsync("zqx-avaliadora", EmptyingWorld.FirstDomain);
        await using var host = await StartAsync(world);

        var page = await PageAsync(host, ScreenPaths.Progress, evaluator);

        Assert.Equal(
            [
                ("Com texto", Hidden), ("Esvaziado", "0"), ("Com pedido de reversão", "0"), ("Total", Hidden),
                ("Aberto", "0"), ("Aceito", "1"), ("Rejeitado", "0"), ("Total", "1"),
            ],
            CellsOf(page));
        Assert.Contains("Contagens abaixo do limite deste domínio não aparecem", page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task ChangeBelowTheLimitDoesNotReachTheScreen()
    {
        await using var world = await EmptyingWorld.CreateAsync();
        await world.AddItemsAsync(Limit);
        var evaluator = await world.EvaluatorAsync("zqx-avaliadora", EmptyingWorld.FirstDomain);
        await using var host = await StartAsync(world);
        var whole = await PageAsync(host, ScreenPaths.Progress, evaluator);
        Assert.Equal(EmptyingOutcome.Emptied, (await world.EmptyAsync(world.Curator, EmptyingMotive.ContractRequirement, "PROT-2026/0623")).Outcome);

        var cut = await PageAsync(host, ScreenPaths.Progress, evaluator);

        Assert.Equal([("Com texto", "6"), ("Esvaziado", "0"), ("Com pedido de reversão", "0"), ("Total", "6")], CellsOf(whole).Take(4));
        Assert.Equal(CellsOf(whole).Take(4), CellsOf(cut).Take(4));
        Assert.DoesNotContain(CellsOf(cut), cell => cell.Value == "5");
    }

    [DatabaseFact]
    public async Task NoSliceGivesBackACountHiddenInAnother()
    {
        await using var world = await EmptyingWorld.CreateAsync();
        await world.AddItemsAsync((2 * Limit) - 1);
        var other = await world.AddBatchAsync();
        await world.AddItemsAsync(2, other);
        var evaluator = await world.EvaluatorAsync("zqx-avaliadora", EmptyingWorld.FirstDomain);
        await using var host = await StartAsync(world);

        var domain = await PageAsync(host, ScreenPaths.Progress, evaluator);
        var first = await PageAsync(host, $"{ScreenPaths.Progress}?{ProgressScreen.BatchKey}=1", evaluator);
        var second = await PageAsync(host, $"{ScreenPaths.Progress}?{ProgressScreen.BatchKey}={other}", evaluator);

        Assert.Equal([("Com texto", "10"), ("Esvaziado", "0"), ("Com pedido de reversão", "0"), ("Total", "10")], CellsOf(first));
        Assert.Equal([("Com texto", Hidden), ("Esvaziado", "0"), ("Com pedido de reversão", "0"), ("Total", Hidden)], CellsOf(second));
        Assert.Equal([("Com texto", Hidden), ("Esvaziado", "0"), ("Com pedido de reversão", "0"), ("Total", Hidden)], CellsOf(domain).Take(4));
        Assert.Equal([("Aberto", "0"), ("Aceito", "2"), ("Rejeitado", "0"), ("Total", "2")], CellsOf(domain).Skip(4));
    }

    [DatabaseFact]
    public async Task MetricsReadIsRecordedWithTheGrant()
    {
        await using var world = await EmptyingWorld.CreateAsync();
        var evaluator = await world.EvaluatorAsync("zqx-avaliadora", EmptyingWorld.FirstDomain);
        await using var host = await StartAsync(world);
        var grant = (await world.StoredAsync($"SELECT id::text FROM public.domain_grant WHERE person_id = {evaluator} AND revoked_at IS NULL")).Single();
        var before = (await world.StoredAsync("SELECT clock_timestamp()::text")).Single();

        _ = await PageAsync(host, ScreenPaths.Progress, evaluator);
        _ = await PageAsync(host, $"{ScreenPaths.Progress}?{ProgressScreen.BatchKey}=1", evaluator);

        Assert.Equal(
            [$"{evaluator} domain 1 concessao/{grant} true", $"{evaluator} domain 1 concessao/{grant}/lote/1 true"],
            await world.StoredAsync(
                "SELECT actor_person_id || ' ' || item_kind || ' ' || item_id || ' ' || reference || ' ' || "
                + $"(occurred_at BETWEEN '{before}'::timestamptz AND clock_timestamp()) FROM public.custody_event "
                + "WHERE step = 'metrics_read' ORDER BY sequence"));
    }

    [DatabaseFact]
    public async Task NoCampaignIsSaidUntilPhaseEight()
    {
        await using var world = await EmptyingWorld.CreateAsync();
        var evaluator = await world.EvaluatorAsync("zqx-avaliadora", EmptyingWorld.FirstDomain);
        await using var host = await StartAsync(world);

        var page = await PageAsync(host, ScreenPaths.Progress, evaluator);

        Assert.Contains("Aviso:</span> Nenhuma campanha neste domínio. Os números abaixo são do acervo.", page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task BatchInTheAddressNarrowsTheItemsAndOnlyABatchOfTheDomainAnswers()
    {
        await using var world = await EmptyingWorld.CreateAsync();
        var evaluator = await world.EvaluatorAsync("zqx-avaliadora", EmptyingWorld.FirstDomain);
        await using var host = await StartAsync(world);

        var ofTheBatch = await PageAsync(host, $"{ScreenPaths.Progress}?{ProgressScreen.BatchKey}=1", evaluator);
        var (otherDomain, otherDomainBody) = await AnswerOfAsync(host, $"{ScreenPaths.Progress}?{ProgressScreen.BatchKey}=2", evaluator);
        var (none, noneBody) = await AnswerOfAsync(host, $"{ScreenPaths.Progress}?{ProgressScreen.BatchKey}=999", evaluator);
        var (notABatch, _) = await AnswerOfAsync(host, $"{ScreenPaths.Progress}?{ProgressScreen.BatchKey}=zqx", evaluator);

        Assert.Contains($"<h1>Andamento de {First}, lote 1</h1>", ofTheBatch, StringComparison.Ordinal);
        Assert.Contains("Itens por condição no lote 1, só números", ofTheBatch, StringComparison.Ordinal);
        Assert.Equal([("Com texto", Hidden), ("Esvaziado", "0"), ("Com pedido de reversão", "0"), ("Total", Hidden)], CellsOf(ofTheBatch));
        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound), (otherDomain, none, notABatch));
        Assert.Equal(WithoutAddress(noneBody), WithoutAddress(otherDomainBody));
    }

    [DatabaseFact]
    public async Task DomainWithoutALimitIsUnavailableAndReadsNothing()
    {
        await using var world = await EmptyingWorld.CreateAsync();
        var evaluator = await world.EvaluatorAsync("zqx-avaliadora", EmptyingWorld.FirstDomain);
        await using var host = await StartAsync(world, limits: new Dictionary<string, int>(StringComparer.Ordinal) { [Second] = Limit });

        var (status, _) = await AnswerOfAsync(host, ScreenPaths.Progress, evaluator);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
        Assert.Equal(["0"], await world.StoredAsync(MetricsEvents));
    }

    [Fact]
    public async Task WithNoDatabaseDeclaredTheHostSaysItCannot()
    {
        await using var host = await SessionedHost.StartAsync(services => services, ProgressScreensEndpoint.Map, Token);

        using var read = await host.GetAsync(ScreenPaths.Progress, host.Sessions.Open(7), encrypted: true, Token);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, read.StatusCode);
    }

    private static Task<SessionedHost> StartAsync(EmptyingWorld world, IReadOnlyDictionary<string, int>? limits = null, DomainGrants? grants = null) =>
        SessionedHost.StartAsync(
            services => services
                .AddSingleton(new ServiceCollection().AddSingleton(world.Source).BuildServiceProvider())
                .AddSingleton(provider => new OperatorAdministration(
                    new PersonRegistry(world.Source), new PersonCredentials(world.Source, new PasswordDerivation(1)), provider.GetRequiredService<SessionStore>(), new PersonNotices(world.Source)))
                .AddSingleton(grants ?? new RegisteredDomainGrants(world.Source))
                .AddSingleton(new DomainListing(world.Source))
                .AddSingleton(new ProgressDesk(world.Source, limits ?? new Dictionary<string, int>(StringComparer.Ordinal) { [First] = Limit, [Second] = Limit })),
            routes =>
            {
                ScreenGate.Use((IApplicationBuilder)routes);
                ProgressScreensEndpoint.Map(routes);
            },
            Token);

    private static async Task<string> PageAsync(SessionedHost host, string route, long person)
    {
        var (status, body) = await AnswerOfAsync(host, route, person);
        Assert.Equal(HttpStatusCode.OK, status);
        return WebUtility.HtmlDecode(System.Text.Encoding.UTF8.GetString(body));
    }

    private static async Task<(HttpStatusCode Status, byte[] Body)> AnswerOfAsync(SessionedHost host, string route, long person)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(route, UriKind.Relative));
        request.Headers.Accept.ParseAdd(Browser);
        using var response = await host.SendAsync(request, host.Sessions.Open(person), encrypted: true, Token);
        return (response.StatusCode, await response.Content.ReadAsByteArrayAsync(Token));
    }

    /// <summary>Each row of the tables of counts, in the order of the page: what is counted and what its cell says, without the markup.</summary>
    private static List<(string Name, string Value)> CellsOf(string page) =>
        [.. Row().Matches(page).Select(row => (row.Groups["name"].Value, Tag().Replace(row.Groups["value"].Value, string.Empty).Trim()))];

    /// <summary>The page with the address the domain selector sends back to, which is the one the person asked and says nothing of the route.</summary>
    private static string WithoutAddress(byte[] page) => AddressOfTheSelector().Replace(System.Text.Encoding.UTF8.GetString(page), string.Empty);

    /// <summary>The page without the address of the selector and without which of its domains is marked chosen, which is the one the person asked for.</summary>
    // The choice is the domain asked, marked in the selector and said in words in the header; both are among the domains the gate believes granted, never another.
    private static string WithoutChoice(byte[] page) => SaidDomain().Replace(Chosen().Replace(WithoutAddress(page), string.Empty), string.Empty);

    [GeneratedRegex("action=\"[^\"]*\"", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex AddressOfTheSelector();

    [GeneratedRegex(" selected(=\"[^\"]*\")?", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Chosen();

    [GeneratedRegex("<p id=\"cabecalho-dominio\"[^>]*>.*?</p>", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex SaidDomain();

    [GeneratedRegex("role=\"rowheader\" class=\"data-table__plain\">(?<name>[^<]+)</th>\\s*<td data-header=\"[^\"]*\" role=\"cell\">(?<value>.*?)</td>", RegexOptions.Singleline, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Row();

    [GeneratedRegex("<[^>]+>", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Tag();
}
