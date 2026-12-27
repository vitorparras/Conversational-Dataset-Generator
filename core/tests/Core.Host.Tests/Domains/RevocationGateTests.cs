using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http.Headers;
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
/// A revocation cuts at the next request, with no restart (#114, #601 CA-4): behind the real gate and the source of grants of production, a session opened before the last revocation of a
/// grant of the person ends, whether a person revoked it or the command did, and answers as a session that ended; the person enters again and keeps the other domain, and only it.
/// </summary>
[Trait("Category", "Database")]
public sealed class RevocationGateTests
{
    private const string DomainA = "zqx-dominio-a";
    private const string DomainB = "zqx-dominio-b";
    private const string DomainC = "zqx-dominio-c";
    private const string Curator = "zqx-curadora";
    private const string Granter = "zqx-concedente";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task RevokedPersonIsDeniedOnTheNextRequestWithoutRestart()
    {
        await using var database = await SeededAsync();
        await using var host = await HostAsync(database);
        _ = await CommandAsync(database, "grant-domain", DomainA);
        var session = host.Open();
        var before = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => host.PageAsync(session)));

        Assert.Equal(DomainGrantOutcome.Revoked, await host.RevokeAsync(DomainA));
        using var page = await host.SendAsync(session, asksForPage: true);
        using var json = await host.SendAsync(session, asksForPage: false);

        Assert.All(before, seen => Assert.Contains(DomainA, seen, StringComparison.Ordinal));
        Assert.Equal((HttpStatusCode.SeeOther, "/entrada?volta=%2Flotes"), (page.StatusCode, page.Headers.Location?.OriginalString));
        Assert.Equal(HttpStatusCode.Unauthorized, json.StatusCode);
        Assert.Null(host.Resolve(session));
    }

    [DatabaseFact]
    public async Task RevocationByCommandEndsTheSessionsToo()
    {
        await using var database = await SeededAsync();
        await using var host = await HostAsync(database);
        _ = await CommandAsync(database, "grant-domain", DomainA);
        var first = host.Open();
        var second = host.Open();
        Assert.Contains(DomainA, await host.PageAsync(first), StringComparison.Ordinal);

        Assert.Equal(ExitCode.Success, await CommandAsync(database, "revoke-domain-grant", DomainA));
        using var firstAfter = await host.SendAsync(first, asksForPage: true);
        using var secondAfter = await host.SendAsync(second, asksForPage: true);

        Assert.Equal((HttpStatusCode.SeeOther, HttpStatusCode.SeeOther), (firstAfter.StatusCode, secondAfter.StatusCode));
        Assert.Equal((null, null), (host.Resolve(first), host.Resolve(second)));
    }

    [DatabaseFact]
    public async Task RevocationInOneDomainKeepsTheOther()
    {
        await using var database = await SeededAsync();
        await using var host = await HostAsync(database);
        _ = await CommandAsync(database, "grant-domain", DomainA);
        _ = await CommandAsync(database, "grant-domain", DomainB);
        _ = await CommandAsync(database, "grant-domain", DomainC);
        var old = host.Open();
        var both = await host.PageAsync(old);

        Assert.Equal(DomainGrantOutcome.Revoked, await host.RevokeAsync(DomainA));
        using var refused = await host.SendAsync(old, asksForPage: true);
        var again = await host.PageAsync(host.Open());

        Assert.Equal((true, true), (both.Contains(DomainA, StringComparison.Ordinal), both.Contains(DomainB, StringComparison.Ordinal)));
        Assert.Equal(HttpStatusCode.SeeOther, refused.StatusCode);
        Assert.Equal((false, true, true), (again.Contains(DomainA, StringComparison.Ordinal), again.Contains(DomainB, StringComparison.Ordinal), again.Contains(DomainC, StringComparison.Ordinal)));
    }

    [DatabaseFact]
    public async Task RenewalKeepsTheSessionOpen()
    {
        await using var database = await SeededAsync();
        await using var host = await HostAsync(database);
        _ = await CommandAsync(database, "grant-domain", DomainA);
        var session = host.Open();

        Assert.Equal(DomainGrantOutcome.Renewed, await host.RenewAsync(DomainA, new DateOnly(2999, 12, 30)));
        var after = await host.PageAsync(session);

        Assert.Contains(DomainA, after, StringComparison.Ordinal);
        Assert.NotNull(host.Resolve(session));
    }

    private static async Task<ScratchDatabase> SeededAsync()
    {
        var database = await ScratchDatabase.MigratedAsync();
        await database.RunAsOwnerAsync(
            $"INSERT INTO public.domain (name) VALUES ('{DomainA}'), ('{DomainB}'), ('{DomainC}')",
            $"INSERT INTO public.person (name, function_name) VALUES ('{Curator}', 'Curadoria do acervo'), ('{Granter}', 'Curadoria do acervo')");
        await database.RunAsOwnerAsync(SeededBatches.Statements(1));
        return database;
    }

    private static async Task<ExitCode> CommandAsync(ScratchDatabase database, string word, string domain)
    {
        await using var owner = NpgsqlDataSource.Create(database.OwnerConnectionString);
        using var output = new StringWriter();
        using var error = new StringWriter();
        var terms = word == "grant-domain" ? new DomainGrantTerms(new DateOnly(2999, 12, 31), "zqx-finalidade", "zqx-termo-1", "Curadoria do acervo") : null;
        return await DomainGrantMode.WriteAsync(owner, new DomainGrantMode.Request(word, Curator, domain, terms), new DomainGenerationMode.Words(output, error));
    }

    [SuppressMessage("Reliability", "CA2000", Justification = "The screens take the source and the host they are given and let go of them with themselves.")]
    private static async Task<Screens> HostAsync(ScratchDatabase database)
    {
        var source = NpgsqlDataSource.Create(database.AppConnectionString);
        var people = new PersonRegistry(source);
        var curator = (await people.IdOfAsync(Curator, Token))!.Value;
        var granter = (await people.IdOfAsync(Granter, Token))!.Value;
        var staff = new OperatorAdministration(
            people,
            new PersonCredentials(source, new PasswordDerivation(1)),
            new SessionStore(new SessionLifetimes(TimeSpan.FromMinutes(30), TimeSpan.FromHours(8)), TimeProvider.System),
            new PersonNotices(source));
        var host = await SessionedHost.StartAsync(
            services => services.AddSingleton(new ServiceCollection().BuildServiceProvider()).AddSingleton(staff).AddSingleton(new BatchRegister(source)).AddSingleton<RunningSubmissions>()
                .AddSingleton(new DomainListing(source)).AddSingleton<DomainGrants>(new RegisteredDomainGrants(source)),
            routes =>
            {
                ScreenGate.Use((IApplicationBuilder)routes);
                BatchScreensEndpoint.Map(routes);
            },
            Token);
        return new Screens(host, source, curator, granter);
    }

    private sealed class Screens(SessionedHost host, NpgsqlDataSource source, long curator, long granter) : IAsyncDisposable
    {
        internal string Open() => host.Sessions.Open(curator);

        internal long? Resolve(string session) => host.Sessions.Resolve(session);

        internal async Task<DomainGrantOutcome> RevokeAsync(string domain)
        {
            await using var seen = source.CreateCommand(
                "SELECT g.id FROM public.domain_grant g JOIN public.person p ON p.id = g.person_id JOIN public.domain d ON d.id = g.domain_id "
                + "WHERE p.name = @person AND d.name = @domain AND g.revoked_at IS NULL");
            _ = seen.Parameters.AddWithValue("person", Curator);
            _ = seen.Parameters.AddWithValue("domain", domain);
            var grant = (long)(await seen.ExecuteScalarAsync(Token))!;
            return await new DomainGrantRegistry(source).RevokeAsync(granter, grant, Curator, domain, Token);
        }

        internal Task<DomainGrantOutcome> RenewAsync(string domain, DateOnly until) => new DomainGrantRegistry(source).RenewAsync(granter, Curator, domain, until, Token);

        internal async Task<HttpResponseMessage> SendAsync(string session, bool asksForPage)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/lotes", UriKind.Relative));
            if (asksForPage)
            {
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));
            }

            return await host.SendAsync(request, session, encrypted: true, Token);
        }

        internal async Task<string> PageAsync(string session)
        {
            using var response = await host.GetAsync("/lotes", session, encrypted: true, Token);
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
