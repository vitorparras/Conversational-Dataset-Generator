using System.Diagnostics.CodeAnalysis;
using System.Net;
using Core.Host.Domains;
using Core.Host.Endpoints;
using Core.Host.Operators;
using Core.Host.Screens;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Sessions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Core.Host.Tests.Domains;

/// <summary>
/// The screens of the grants (#601, #114, #113 CA-5): behind the real gate, only the curation with the domain of work granted reaches them; a grant missing a field, or longer than the
/// maximum configured, is said at its field and writes nothing; a revocation ends every session of the person; the list keeps the expired and the revoked, with no content of material.
/// </summary>
[Trait("Category", "Database")]
public sealed class GrantScreensRouteTests
{
    private const string Domain = "zqx-dominio-a";
    private const string Curator = "zqx-curadora";
    private const string Annotator = "zqx-anotadora";
    private const string Newcomer = "zqx-recem-chegada";
    private const string Browser = "text/html";
    private const int MaximumDays = 90;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task OnlyCurationOfTheDomainReachesTheGrants()
    {
        await using var database = await SeededAsync();
        await using var host = await HostAsync(database);
        await host.GrantAsOwnerAsync(Annotator, "Anotação", DateOnly.FromDateTime(DateTime.UtcNow).AddDays(30));

        var statuses = new List<HttpStatusCode>();
        foreach (var (who, path) in new[] { (Curator, ScreenPaths.Grants), (Annotator, ScreenPaths.Grants), (Newcomer, ScreenPaths.Grants), (Annotator, ScreenPaths.GrantNew) })
        {
            using var response = await host.GetAsync(who, path);
            statuses.Add(response.StatusCode);
        }

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound], statuses);
    }

    [DatabaseTheory]
    [InlineData(GrantRefusal.FunctionField, "escolha a função neste domínio")]
    [InlineData(GrantRefusal.PurposeField, "escreva a finalidade")]
    [InlineData(GrantRefusal.TermField, "o termo leva letras, dígitos")]
    [InlineData(GrantRefusal.UntilField, "escolha o último dia")]
    public async Task GrantWithoutFunctionPurposeTermOrEndIsSaidOnTheField(string missing, string said)
    {
        await using var database = await SeededAsync();
        await using var host = await HostAsync(database);
        var form = Complete(DateOnly.FromDateTime(DateTime.UtcNow).AddDays(10));
        form[missing] = "";

        using var response = await host.PostAsync(ScreenPaths.GrantNew, form);
        var page = await TextOf(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains($"Nada foi concedido: {said}", page, StringComparison.Ordinal);
        Assert.Contains("aria-invalid=\"true\"", page, StringComparison.Ordinal);
        Assert.Equal(0L, await host.GrantsOfAsync(Newcomer));
    }

    [DatabaseFact]
    public async Task GrantLongerThanTheMaximumIsSaidOnTheField()
    {
        await using var database = await SeededAsync();
        await using var host = await HostAsync(database);
        var last = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(MaximumDays);

        using var longer = await host.PostAsync(ScreenPaths.GrantNew, Complete(last.AddDays(1)));
        var page = await TextOf(longer);
        using var longest = await host.PostAsync(ScreenPaths.GrantNew, Complete(last));

        Assert.Equal(HttpStatusCode.BadRequest, longer.StatusCode);
        Assert.Contains($"Nada foi concedido: o prazo vai no máximo até {GrantLine.Shown(last)}.", page, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.SeeOther, longest.StatusCode);
        Assert.StartsWith($"{ScreenPaths.Grants}?{GrantsScreen.GrantedKey}=", longest.Headers.Location?.OriginalString, StringComparison.Ordinal);
        Assert.Equal(1L, await host.GrantsOfAsync(Newcomer));
    }

    [DatabaseFact]
    public async Task GrantToSelfIsSaidOnThePersonAndWritesNothing()
    {
        await using var database = await SeededAsync();
        await using var host = await HostAsync(database);
        var form = Complete(DateOnly.FromDateTime(DateTime.UtcNow).AddDays(10));
        form[GrantRefusal.GranteeField] = Curator;

        using var response = await host.PostAsync(ScreenPaths.GrantNew, form);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Nada foi concedido: ninguém concede acesso a si.", await TextOf(response), StringComparison.Ordinal);
        Assert.Equal(1L, await host.GrantsOfAsync(Curator));
    }

    [DatabaseFact]
    public async Task RevocationEndsEverySessionOfThePerson()
    {
        await using var database = await SeededAsync();
        await using var host = await HostAsync(database);
        await host.GrantAsOwnerAsync(Annotator, "Anotação", DateOnly.FromDateTime(DateTime.UtcNow).AddDays(30));
        var sessions = new[] { host.Open(Annotator), host.Open(Annotator) };
        var id = await host.InForceIdAsync(Annotator);

        using var confirm = await host.GetAsync(Curator, ScreenPaths.GrantRevokeOf(id));
        using var revoked = await host.PostAsync(ScreenPaths.GrantRevokeOf(id), []);
        using var list = await host.GetAsync(Curator, revoked.Headers.Location!.OriginalString);
        var said = await TextOf(list);

        Assert.Contains($"Revogar o acesso de {Annotator} a {Domain}?", await TextOf(confirm), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.SeeOther, revoked.StatusCode);
        Assert.Contains($"{Annotator} não alcança mais {Domain}. 2 sessões terminaram.", said, StringComparison.Ordinal);
        Assert.All(sessions, session => Assert.Null(host.Resolve(session)));
        Assert.Equal(1L, await host.CountAsync($"SELECT count(*) FROM public.domain_grant g JOIN public.person p ON p.id = g.person_id WHERE p.name = '{Annotator}' AND g.revoked_by_person IS NOT NULL"));
    }

    [DatabaseFact]
    public async Task GrantHistoryKeepsExpiredAndRevoked()
    {
        await using var database = await SeededAsync();
        await using var host = await HostAsync(database);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await host.GrantAsOwnerAsync(Annotator, "Anotação", today.AddDays(3));
        await host.GrantAsOwnerAsync(Newcomer, "Avaliação", today.AddDays(60));
        await database.RunAsOwnerAsync(
            $"INSERT INTO public.domain_grant (person_id, domain_id, granted_at, expires_at, purpose, term_reference, function_name) SELECT p.id, d.id, now() - interval '20 days', now() - interval '10 days', 'zqx-finalidade', 'ZQX-TERMO-3', 'Anotação' FROM public.person p, public.domain d WHERE p.name = '{Annotator}' AND d.name = '{Domain}'");
        var revokedId = await host.InForceIdAsync(Newcomer);
        using var revoked = await host.PostAsync(ScreenPaths.GrantRevokeOf(revokedId), []);

        using var all = await host.GetAsync(Curator, ScreenPaths.Grants);
        var page = await TextOf(all);
        using var expiredOnly = await host.GetAsync(Curator, $"{ScreenPaths.Grants}?{GrantsScreen.SituationKey}={GrantsScreen.ExpiredState}");
        var filtered = await TextOf(expiredOnly);

        Assert.Equal(HttpStatusCode.SeeOther, revoked.StatusCode);
        Assert.Contains("Vence em breve", page, StringComparison.Ordinal);
        Assert.Matches($"(?s)>{Annotator}</th>(?:(?!</tr>).)*Vencida</span>", page);
        Assert.Contains($"Revogada em {GrantLine.Shown(today)}", page, StringComparison.Ordinal);
        Assert.Contains(GrantLine.Shown(today.AddDays(3)), page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqx-finalidade", page, StringComparison.Ordinal);
        Assert.DoesNotContain(">" + Curator + "<", page, StringComparison.Ordinal);
        Assert.Matches($"(?s)>{Annotator}</th>(?:(?!</tr>).)*Vencida</span>", filtered);
        Assert.DoesNotContain("Vence em breve", filtered, StringComparison.Ordinal);
        Assert.DoesNotContain("Revogada em", filtered, StringComparison.Ordinal);
    }

    private static Dictionary<string, string> Complete(DateOnly until) => new(StringComparer.Ordinal)
    {
        [GrantRefusal.GranteeField] = Newcomer,
        [GrantRefusal.FunctionField] = "Anotação",
        [GrantRefusal.UntilField] = until.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        [GrantRefusal.PurposeField] = "zqx-finalidade",
        [GrantRefusal.TermField] = "ZQX-TERMO-1",
    };

    private static async Task<string> TextOf(HttpResponseMessage response) => WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Token));

    private static async Task<ScratchDatabase> SeededAsync()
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

    [SuppressMessage("Reliability", "CA2000", Justification = "The screens take the source and the host they are given and let go of them with themselves.")]
    private static async Task<Screens> HostAsync(ScratchDatabase database)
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
                .AddSingleton(provider => new GrantDesk(source, provider.GetRequiredService<SessionStore>(), new GrantLimits(MaximumDays, 7), TimeProvider.System)),
            routes =>
            {
                ScreenGate.Use((IApplicationBuilder)routes);
                GrantScreensEndpoint.Map(routes);
            },
            Token);
        return new Screens(host, source, owner, ids);
    }

    private sealed class Screens(SessionedHost host, NpgsqlDataSource source, NpgsqlDataSource owner, Dictionary<string, long> ids) : IAsyncDisposable
    {
        internal string Open(string person) => host.Sessions.Open(ids[person]);

        internal long? Resolve(string session) => host.Sessions.Resolve(session);

        internal async Task<HttpResponseMessage> GetAsync(string person, string path)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
            request.Headers.Accept.ParseAdd(Browser);
            return await host.SendAsync(request, Open(person), encrypted: true, Token);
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
}
