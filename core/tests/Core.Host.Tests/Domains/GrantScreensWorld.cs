using System.Diagnostics.CodeAnalysis;
using System.Net;
using Core.Host.Domains;
using Core.Host.Endpoints;
using Core.Host.Operators;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Sessions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Core.Host.Tests.Domains;

/// <summary>
/// One domain behind the real gate with the screens of the grants: a curator granted, and an annotator and a newcomer with no grant yet; the requests go as the person named, and
/// a post always as the curator.
/// </summary>
internal sealed class GrantScreensWorld(SessionedHost host, NpgsqlDataSource source, NpgsqlDataSource owner, Dictionary<string, long> ids) : IAsyncDisposable
{
    internal const string Domain = "zqx-dominio-a";
    internal const string Curator = "zqx-curadora";
    internal const string Annotator = "zqx-anotadora";
    internal const string Newcomer = "zqx-recem-chegada";
    internal const int MaximumDays = 90;
    internal const int LeadDays = 7;
    private const string Browser = "text/html";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    internal static async Task<string> TextOf(HttpResponseMessage response) => WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Token));

    internal static async Task<ScratchDatabase> SeededAsync()
    {
        var database = await ScratchDatabase.MigratedAsync();
        await database.RunAsOwnerAsync(
            $"INSERT INTO public.domain (name) VALUES ('{Domain}')",
            $"INSERT INTO public.person (name, function_name) VALUES ('{Curator}', 'Curadoria do acervo'), ('{Annotator}', 'Anotação'), ('{Newcomer}', 'Anotação')");
        await using var owner = NpgsqlDataSource.Create(database.OwnerConnectionString);
        var terms = new DomainGrantTerms(DateOnly.FromDateTime(DateTime.UtcNow).AddDays(30), "zqx-finalidade", "ZQX-TERMO-0", "Curadoria do acervo");
        Assert.Equal(DomainGrantOutcome.Granted, await new DomainGrantRegistry(owner).GrantAsync(Curator, Domain, terms, Token));
        return database;
    }

    /// <summary>Starts the screens of the grants behind the real gate; the list judges the situation of a grant by the clock given, the system one when none is.</summary>
    [SuppressMessage("Reliability", "CA2000", Justification = "The screens take the source and the host they are given and let go of them with themselves.")]
    internal static async Task<GrantScreensWorld> HostAsync(ScratchDatabase database, TimeProvider? clock = null)
    {
        var source = NpgsqlDataSource.Create(database.AppConnectionString);
        var owner = NpgsqlDataSource.Create(database.OwnerConnectionString);
        var people = new PersonRegistry(source);
        var ids = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var person in new[] { Curator, Annotator, Newcomer })
        {
            ids[person] = (await people.IdOfAsync(person, Token))!.Value;
        }

        var staff = new OperatorAdministration(
            people,
            new PersonCredentials(source, new PasswordDerivation(1)),
            new SessionStore(new SessionLifetimes(TimeSpan.FromMinutes(30), TimeSpan.FromHours(8)), TimeProvider.System),
            new PersonNotices(source));
        var host = await SessionedHost.StartAsync(
            services => services.AddSingleton(new ServiceCollection().BuildServiceProvider()).AddSingleton(staff).AddSingleton<DomainGrants>(new RegisteredDomainGrants(source))
                .AddSingleton(provider => new GrantDesk(source, provider.GetRequiredService<SessionStore>(), new GrantLimits(MaximumDays, LeadDays), clock ?? TimeProvider.System)),
            routes =>
            {
                ScreenGate.Use((IApplicationBuilder)routes);
                GrantScreensEndpoint.Map(routes);
            },
            Token);
        return new GrantScreensWorld(host, source, owner, ids);
    }

    internal string Open(string person) => host.Sessions.Open(ids[person]);

    internal long? Resolve(string session) => host.Sessions.Resolve(session);

    internal async Task<HttpResponseMessage> GetAsync(string person, string path)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        request.Headers.Accept.ParseAdd(Browser);
        return await host.SendAsync(request, Open(person), encrypted: true, Token);
    }

    internal async Task<string> PageAsync(string person, string path)
    {
        using var response = await GetAsync(person, path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await TextOf(response);
    }

    internal async Task<HttpResponseMessage> PostAsync(string path, IEnumerable<KeyValuePair<string, string>> form)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(path, UriKind.Relative)) { Content = new FormUrlEncodedContent(form) };
        request.Headers.Accept.ParseAdd(Browser);
        return await host.SendAsync(request, Open(Curator), encrypted: true, Token);
    }

    internal async Task GrantAsOwnerAsync(string person, string function, DateOnly until) =>
        Assert.Equal(DomainGrantOutcome.Granted, await new DomainGrantRegistry(owner).GrantAsync(person, Domain, new DomainGrantTerms(until, "zqx-finalidade", "ZQX-TERMO-2", function), Token));

    internal Task<long> InForceIdAsync(string person) =>
        CountAsync($"SELECT g.id FROM public.domain_grant g JOIN public.person p ON p.id = g.person_id WHERE p.name = '{person}' AND g.revoked_at IS NULL AND g.expires_at > now()");

    internal Task<long> GrantsOfAsync(string person) =>
        CountAsync($"SELECT count(*) FROM public.domain_grant g JOIN public.person p ON p.id = g.person_id WHERE p.name = '{person}'");

    internal async Task<long> CountAsync(string sql)
    {
        await using var command = owner.CreateCommand(sql);
        return Convert.ToInt64(await command.ExecuteScalarAsync(Token), System.Globalization.CultureInfo.InvariantCulture);
    }

    public async ValueTask DisposeAsync()
    {
        await host.DisposeAsync();
        await source.DisposeAsync();
        await owner.DisposeAsync();
    }
}
