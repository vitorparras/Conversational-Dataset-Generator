using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using Core.Annotation;
using Core.Host.Endpoints;
using Core.Host.Operators;
using Core.Persistence.Content;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Sessions;
using Core.Platform.Startup;
using Core.Tests.Support.Annotation;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Core.Host.Tests.Annotation;

/// <summary>
/// The screen of the taxonomy (K3 of #613) behind the real gate and the grants of production, over the synthetic file the check of the start loads and writes: the version and since when
/// it is in force, every category with its definition and what it includes and excludes, and the axes (CA-1); the four functions that hold a domain reach it, the administration and the
/// audit find an address that does not exist, and with no grant the screen says why.
/// </summary>
[Trait("Category", "Database")]
public sealed class TaxonomyScreenRouteTests
{
    private const string Browser = "text/html,application/xhtml+xml;q=0.9,*/*;q=0.8";
    private const string Missing = "/zqx-nao-existe-6130";
    private const string Loaded = "zqx-domain-a";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string> WithADomain => new(PersonFunctions.Accepted.Where(PersonFunctions.HoldsADomain));

    [DatabaseFact]
    public async Task TaxonomyScreenShowsVersionAndEveryDefinition()
    {
        var before = DateTimeOffset.UtcNow;
        await using var world = await WorldAsync(PersonFunctions.Annotation, Loaded);
        var after = DateTimeOffset.UtcNow;

        var (status, page) = await AnswerOfAsync(world, ScreenPaths.Codebook);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains($"<h1>Taxonomia de {Loaded}</h1>", page, StringComparison.Ordinal);
        Assert.Contains(new[] { before, after }.Select(day => $"<p class=\"status\">Versão ensaio-1, vigente desde <time datetime=\"{day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}T"), shown => page.Contains(shown, StringComparison.Ordinal));
        Assert.Contains("<dt>Categoria ZQX A</dt>", page, StringComparison.Ordinal);
        Assert.Contains("Definição sintética de ensaio, sem trecho de material real.", page, StringComparison.Ordinal);
        Assert.Contains("<dt>Subcategoria ZQX A1</dt>", page, StringComparison.Ordinal);
        Assert.Contains("Subcategoria sintética de ensaio, filha de zqx-cat-a.", page, StringComparison.Ordinal);
        Assert.Contains("Subcategoria de Categoria ZQX A", page, StringComparison.Ordinal);
        Assert.Contains("<dt>Categoria ZQX B</dt>", page, StringComparison.Ordinal);
        Assert.Contains("Outra definição sintética de ensaio.", page, StringComparison.Ordinal);
        Assert.Single(page.Split("<summary>O que inclui e o que não inclui</summary>")[1..]);
        Assert.Contains("<dt>Inclui</dt>", page, StringComparison.Ordinal);
        Assert.Contains("<li>exemplo sintético zqx um</li>", page, StringComparison.Ordinal);
        Assert.Contains("<dt>Não inclui</dt>", page, StringComparison.Ordinal);
        Assert.Contains("<li>exemplo sintético zqx dois</li>", page, StringComparison.Ordinal);
        Assert.Contains("<dt>Eixo ZQX</dt>", page, StringComparison.Ordinal);
        Assert.Contains("<dd>Valor ZQX baixo</dd>", page, StringComparison.Ordinal);
        Assert.Contains("<dd>Valor ZQX alto</dd>", page, StringComparison.Ordinal);
    }

    [DatabaseTheory]
    [MemberData(nameof(WithADomain))]
    public async Task FourFunctionsWithADomainReachTheTaxonomy(string function)
    {
        await using var world = await WorldAsync(function, Loaded);

        var (status, page) = await AnswerOfAsync(world, ScreenPaths.Codebook);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("<dt>Categoria ZQX A</dt>", page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task AdministrationAndAuditGetAnAddressThatDoesNotExist()
    {
        await using var administration = await WorldAsync(PersonFunctions.Administration, granted: null);
        await using var audit = await WorldAsync(PersonFunctions.Audit, granted: null);

        var missing = await AnswerOfAsync(administration, Missing);
        var administering = await AnswerOfAsync(administration, ScreenPaths.Codebook);
        var auditing = await AnswerOfAsync(audit, ScreenPaths.Codebook);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound), (missing.Status, administering.Status, auditing.Status));
        Assert.Equal(missing.Page.Replace(Missing, string.Empty, StringComparison.Ordinal), administering.Page.Replace(ScreenPaths.Codebook, string.Empty, StringComparison.Ordinal));
        Assert.Equal(administering.Page, auditing.Page);
    }

    [DatabaseFact]
    public async Task WithoutGrantTheScreenSaysWhy()
    {
        await using var world = await WorldAsync("Arbitragem", granted: null);

        var (status, page) = await AnswerOfAsync(world, ScreenPaths.Codebook);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("<h1>Taxonomia</h1>", page, StringComparison.Ordinal);
        Assert.Contains("Você não tem concessão em nenhum domínio.", page, StringComparison.Ordinal);
        Assert.DoesNotContain("Categoria ZQX A", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithNoDatabaseDeclaredTheHostSaysItCannot()
    {
        await using var host = await SessionedHost.StartAsync(services => services.AddSingleton(new TaxonomiesInForce()), CodebookScreensEndpoint.Map, Token);

        using var shown = await host.GetAsync(ScreenPaths.Codebook, host.Sessions.Open(7), encrypted: true, Token);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, shown.StatusCode);
    }

    private static async Task<(HttpStatusCode Status, string Page)> AnswerOfAsync(World world, string route)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(route, UriKind.Relative));
        request.Headers.Accept.ParseAdd(Browser);
        using var response = await world.Host.SendAsync(request, world.Session, encrypted: true, Token);
        return (response.StatusCode, WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Token)));
    }

    /// <summary>The domain in the database, its taxonomy loaded and written by the check of the start from the synthetic file, and a person of the function given.</summary>
    [SuppressMessage("Reliability", "CA2000", Justification = "The world takes the database, the source and the host it is given and lets go of them with itself.")]
    private static async Task<World> WorldAsync(string function, string? granted)
    {
        var database = await ScratchDatabase.MigratedAsync();
        await database.RunAsOwnerAsync(
            $"INSERT INTO public.domain (name) VALUES ('{Loaded}')",
            $"INSERT INTO public.person (name, function_name) VALUES ('zqx-pessoa', '{function}')");
        var source = NpgsqlDataSource.Create(database.AppConnectionString);
        var person = (await new PersonRegistry(source).IdOfAsync("zqx-pessoa", Token))!.Value;
        if (granted is not null)
        {
            await SeededGrants.GrantAsync(database, person, granted, function);
        }

        var loaded = int.Parse((await database.FirstColumnAsOwnerAsync($"SELECT id::text FROM public.domain WHERE name = '{Loaded}'"))[0], CultureInfo.InvariantCulture);
        var kept = new TaxonomiesInForce();
        var check = await new TaxonomyCheck(_ => Task.FromResult<IReadOnlyList<TaxonomyDomain>>([new(loaded, Loaded)]), TaxonomyFiles.Folder, CodebookParts.RecorderOf(source, new ReversalScreensWorld.MapKeySource()), kept)
            .RunAsync(Token);
        Assert.Equal(CheckStatus.Passed, check.Status);
        var staff = new OperatorAdministration(
            new PersonRegistry(source),
            new PersonCredentials(source, new PasswordDerivation(1)),
            new SessionStore(new SessionLifetimes(TimeSpan.FromMinutes(30), TimeSpan.FromHours(8)), TimeProvider.System),
            new PersonNotices(source));
        var host = await SessionedHost.StartAsync(
            services => services
                .AddSingleton(staff)
                .AddSingleton(new DomainListing(source))
                .AddSingleton(new TaxonomyVersions(source))
                .AddSingleton<DomainGrants>(new RegisteredDomainGrants(source))
                .AddSingleton(kept),
            routes =>
            {
                ScreenGate.Use((IApplicationBuilder)routes);
                CodebookScreensEndpoint.Map(routes);
            },
            Token);
        return new World(database, source, host, host.Sessions.Open(person));
    }

    private sealed class World(ScratchDatabase database, NpgsqlDataSource source, SessionedHost host, string session) : IAsyncDisposable
    {
        internal SessionedHost Host => host;

        internal string Session => session;

        public async ValueTask DisposeAsync()
        {
            await host.DisposeAsync();
            await source.DisposeAsync();
            await database.DisposeAsync();
        }
    }
}
