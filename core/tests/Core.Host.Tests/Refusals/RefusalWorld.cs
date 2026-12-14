using System.Diagnostics.CodeAnalysis;
using Core.Host.Endpoints;
using Core.Host.Operators;
using Core.Persistence.Custody.Chain;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Sessions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Core.Host.Tests.Refusals;

/// <summary>
/// The routes the host maps behind the real gates, and one that declares no access, over one database with one domain, the people a test seeds, the refusals the chain kept and
/// the ones the log wrote. The gates read the function and the grants of the person from the database, and the refusals go to the chain through the record the composition builds;
/// nothing else of the host touches the database.
/// </summary>
internal sealed class RefusalWorld : IAsyncDisposable
{
    /// <summary>The single domain, the first the database holds.</summary>
    internal const string Domain = "zqx-dominio-recusa";

    /// <summary>A route the world maps beside the ones of the host that declares no access, which no route of the host does.</summary>
    internal const string Unmarked = "/zqx-rota-sem-marca";

    private const string BrowserAccept = "text/html,application/xhtml+xml;q=0.9,*/*;q=0.8";

    private readonly ScratchDatabase database;
    private readonly SessionedHost host;
    private readonly NpgsqlDataSource source;
    private readonly RecordedLog log;

    internal RefusalWorld(ScratchDatabase database, SessionedHost host, NpgsqlDataSource source, RecordedLog log) => (this.database, this.host, this.source, this.log) = (database, host, source, log);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>The lines of the log that say a refusal, which never carry the person.</summary>
    internal IReadOnlyList<string> RefusalLines => [.. log.Lines.Where(line => line.Contains("Acesso negado", StringComparison.Ordinal))];

    [SuppressMessage("Reliability", "CA2000", Justification = "The world takes the database, the source, the log and the host and lets go of them with itself.")]
    public static async Task<RefusalWorld> StartAsync()
    {
        var database = await ScratchDatabase.MigratedAsync();
        await database.RunAsOwnerAsync($"INSERT INTO public.domain (name) VALUES ('{Domain}')");
        var source = NpgsqlDataSource.Create(database.AppConnectionString);
        var log = new RecordedLog();
        var host = await SessionedHost.StartAsync(
            services => services
                .AddSingleton<ILoggerProvider>(log)
                .AddSingleton(provider => new OperatorAdministration(
                    new PersonRegistry(source), new PersonCredentials(source, new PasswordDerivation(1)), provider.GetRequiredService<SessionStore>(), new PersonNotices(source)))
                .AddSingleton<DomainGrants>(new RegisteredDomainGrants(source))
                .AddSingleton(provider => new RefusalRecord(
                    new CustodyChain(source), new RefusalMinute(), provider.GetRequiredService<TimeProvider>())),
            routes =>
            {
                HostRoutes.Map((WebApplication)routes, RecognizerKind.Fake);
                _ = routes.MapGet(Unmarked, () => "zqx");
            },
            Token);
        return new RefusalWorld(database, host, source, log);
    }

    /// <summary>A person of the function given, with no grant.</summary>
    internal async Task<long> PersonAsync(string name, string function)
    {
        await database.RunAsOwnerAsync($"INSERT INTO public.person (name, function_name) VALUES ('{name}', '{function}')");
        return (await new PersonRegistry(source).IdOfAsync(name, Token))!.Value;
    }

    /// <summary>The domain granted to the person with the function given, in force.</summary>
    internal Task GrantAsync(long person, string function) => SeededGrants.GrantAsync(database, person, Domain, function);

    /// <summary>The domain granted to the person with the function given, by a grant whose term ended yesterday, which no production piece writes.</summary>
    internal Task ExpiredGrantAsync(long person, string function) => database.RunAsOwnerAsync(
        "INSERT INTO public.domain_grant (person_id, domain_id, granted_at, expires_at, purpose, term_reference, function_name) " +
        $"SELECT {person}, d.id, now() - interval '2 days', now() - interval '1 day', 'zqx-finalidade: os testes', 'zqx-termo/1', '{function}' FROM public.domain d WHERE d.name = '{Domain}'");

    internal string Open(long person) => host.Sessions.Open(person);

    /// <summary>Asks for the route as a browser asks for a page when <paramref name="page"/> says so, and as a script does otherwise.</summary>
    internal async Task<(int Status, byte[] Body)> AskAsync(string method, string path, string session, bool page = false)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), new Uri(path, UriKind.Relative));
        if (page)
        {
            request.Headers.Accept.ParseAdd(BrowserAccept);
        }

        using var response = await host.SendAsync(request, session, encrypted: true, Token);
        return ((int)response.StatusCode, await response.Content.ReadAsByteArrayAsync(Token));
    }

    /// <summary>The refusals the chain kept, in order, as <c>actor|item kind|item|reason|reference</c>.</summary>
    internal Task<IReadOnlyList<string>> RefusalEventsAsync() => database.FirstColumnAsOwnerAsync(
        "SELECT concat_ws('|', actor_person_id, item_kind, item_id, reason, reference) FROM public.custody_event WHERE step = 'access_refused' ORDER BY sequence");

    public async ValueTask DisposeAsync()
    {
        await host.DisposeAsync();
        await source.DisposeAsync();
        await database.DisposeAsync();
    }
}
