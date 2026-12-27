using System.Diagnostics.CodeAnalysis;
using System.Net;
using Core.Host.Domains;
using Core.Host.Endpoints;
using Core.Host.Operators;
using Core.Host.Submissions;
using Core.Persistence.Domains;
using Core.Persistence.Ingestion;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Sessions;
using Core.Platform.Startup;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Core.Host.Tests.Domains;

/// <summary>
/// The grant by the command reaches the screens (#1091): behind the real gate and the source of grants of production, the curation sees in /lotes the domain granted by grant-domain, and
/// stops seeing it at the next request after revoke-domain-grant, as it never saw it with no grant.
/// </summary>
[Trait("Category", "Database")]
public sealed class GrantedByCommandRouteTests
{
    private const string Domain = "zqx-dominio-a";
    private const string Curator = "zqx-curadora";
    private const string NoGrant = "Você não tem concessão em nenhum domínio.";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task WithNoGrantTheCurationSeesTheListEmptyWithTheMotive()
    {
        await using var database = await SeededAsync();
        await using var host = await HostAsync(database);

        var page = await host.PageAsync();

        Assert.Contains(NoGrant, page, StringComparison.Ordinal);
        Assert.DoesNotContain(Domain, page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task AfterTheGrantByTheCommandTheCurationSeesTheDomainAndAfterTheRevocationNoLonger()
    {
        await using var database = await SeededAsync();
        await using var host = await HostAsync(database);

        var (grantedCode, grantedSaid) = await CommandAsync(database, new DateOnly(2999, 12, 31));
        var seen = await host.PageAsync();
        var (revokedCode, revokedSaid) = await CommandAsync(database, until: null);
        var unseen = await host.PageAsync();

        Assert.Equal((ExitCode.Success, ExitCode.Success), (grantedCode, revokedCode));
        Assert.Contains("Lote 1", seen, StringComparison.Ordinal);
        Assert.Contains(Domain, seen, StringComparison.Ordinal);
        Assert.Contains(NoGrant, unseen, StringComparison.Ordinal);
        AssertNamesNotSaid(grantedSaid, revokedSaid);
    }

    [DatabaseFact]
    public async Task TheOtherScreensOfTheCurationOpenOnlyAfterTheGrantByTheCommand()
    {
        string[] screens = ["/esvaziamento", "/sanitizacao", "/reversao/pedir"];
        await using var database = await SeededAsync();
        await using var host = await HostAsync(database);

        var closed = await Task.WhenAll(screens.Select(host.StatusAsync));
        _ = await CommandAsync(database, new DateOnly(2999, 12, 31));
        var opened = await Task.WhenAll(screens.Select(host.StatusAsync));

        // The gate answers 404 to a screen not reached; past it, each screen answers 503, as no desk of theirs is composed here.
        Assert.All(closed, status => Assert.Equal(HttpStatusCode.NotFound, status));
        Assert.All(opened, status => Assert.Equal(HttpStatusCode.ServiceUnavailable, status));
    }

    [DatabaseFact]
    public async Task GrantingAgainWhileTheGrantIsValidIsRefusedWith44AndTheCurationKeepsTheDomain()
    {
        await using var database = await SeededAsync();
        await using var host = await HostAsync(database);
        _ = await CommandAsync(database, new DateOnly(2999, 12, 31));

        var (againCode, againSaid) = await CommandAsync(database, new DateOnly(2999, 12, 31));

        Assert.Equal(ExitCode.DomainGrantRefused, againCode);
        Assert.Contains("nada foi gravado", againSaid, StringComparison.Ordinal);
        Assert.Contains(Domain, await host.PageAsync(), StringComparison.Ordinal);
        AssertNamesNotSaid(againSaid);
    }

    private static void AssertNamesNotSaid(params string[] said)
    {
        foreach (var text in said)
        {
            Assert.DoesNotContain(Curator, text, StringComparison.Ordinal);
            Assert.DoesNotContain(Domain, text, StringComparison.Ordinal);
        }
    }

    private static async Task<ScratchDatabase> SeededAsync()
    {
        var database = await ScratchDatabase.MigratedAsync();
        await database.RunAsOwnerAsync(
            $"INSERT INTO public.domain (name) VALUES ('{Domain}')",
            $"INSERT INTO public.person (name, function_name) VALUES ('{Curator}', 'Curadoria do acervo')");
        await database.RunAsOwnerAsync(SeededBatches.Statements(1));
        return database;
    }

    private static async Task<(ExitCode Code, string Said)> CommandAsync(ScratchDatabase database, DateOnly? until)
    {
        await using var owner = NpgsqlDataSource.Create(database.OwnerConnectionString);
        using var output = new StringWriter();
        using var error = new StringWriter();
        var word = until is null ? "revoke-domain-grant" : "grant-domain";
        var terms = until is { } day ? new DomainGrantTerms(day, "zqx-finalidade", "zqx-termo-1", "Curadoria do acervo") : null;
        var code = await DomainGrantMode.WriteAsync(owner, new DomainGrantMode.Request(word, Curator, Domain, terms), new DomainGenerationMode.Words(output, error));
        return (code, $"{output}{error}");
    }

    [SuppressMessage("Reliability", "CA2000", Justification = "The screens take the source and the host they are given and let go of them with themselves.")]
    private static async Task<Screens> HostAsync(ScratchDatabase database)
    {
        var source = NpgsqlDataSource.Create(database.AppConnectionString);
        var curator = (await new PersonRegistry(source).IdOfAsync(Curator, Token))!.Value;
        var staff = new OperatorAdministration(
            new PersonRegistry(source),
            new PersonCredentials(source, new PasswordDerivation(1)),
            new SessionStore(new SessionLifetimes(TimeSpan.FromMinutes(30), TimeSpan.FromHours(8)), TimeProvider.System),
            new PersonNotices(source));
        var grants = new RegisteredDomainGrants(source);
        var host = await SessionedHost.StartAsync(
            services => services.AddSingleton(new ServiceCollection().BuildServiceProvider()).AddSingleton(staff).AddSingleton(new BatchRegister(source)).AddSingleton<RunningSubmissions>()
                .AddSingleton(new DomainListing(source)).AddSingleton<DomainGrants>(grants),
            routes =>
            {
                ScreenGate.Use((IApplicationBuilder)routes);
                BatchScreensEndpoint.Map(routes);
                EmptyingScreensEndpoint.Map(routes);
                RerunScreensEndpoint.Map(routes);
                ReversalScreensEndpoint.Map(routes);
            },
            Token);
        return new Screens(host, source, curator);
    }

    private sealed class Screens(SessionedHost host, NpgsqlDataSource source, long curator) : IAsyncDisposable
    {
        internal async Task<HttpStatusCode> StatusAsync(string path)
        {
            using var response = await host.GetAsync(path, host.Sessions.Open(curator), encrypted: true, Token);
            return response.StatusCode;
        }

        internal async Task<string> PageAsync()
        {
            using var response = await host.GetAsync("/lotes", host.Sessions.Open(curator), encrypted: true, Token);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Token));
        }

        public async ValueTask DisposeAsync()
        {
            await host.DisposeAsync();
            await source.DisposeAsync();
        }
    }
}
