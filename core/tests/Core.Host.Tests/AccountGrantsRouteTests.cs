using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Core.Host.Endpoints;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Core.Host.Tests;

/// <summary>
/// The grants of the own account (#596), over the source of grants of production: each grant of the person with its domain, function, last day, purpose and term; the expired marked as
/// expired and the revoked as revoked, never as in force; no grant, an empty list that suggests nothing; and never a grant of another person.
/// </summary>
[Trait("Category", "Database")]
public sealed class AccountGrantsRouteTests
{
    private const string Domain = "zqx-dominio-conta-a";
    private const string Elsewhere = "zqx-dominio-conta-b";
    private const string Person = "zqx-pessoa-conta";
    private const string Other = "zqx-outra-conta";
    private const string Purpose = "zqx-finalidade: anotar o lote piloto";
    private const string OtherPurpose = "zqx-finalidade: da outra pessoa";
    private const string Term = "ZQX-TERMO-0001";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);
    private static readonly string[] Columns = ["Domínio", "Função", "Até", "Finalidade", "Termo", "Situação"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task AccountListsFunctionDomainPurposeTermAndEnd()
    {
        await using var database = await SeededAsync();
        await GrantAsync(database, Person, Domain, Purpose, "now()", "current_date + 31");

        var page = await PageOfAsync(database, Person);

        Assert.Equal(Columns, Headers(page).Where(Columns.Contains));
        Assert.Equal(
            (Domain, "Anotação", Shown(DateTime.UtcNow.AddDays(30)), Purpose, Term, "Vigente"),
            (Cell(page, "Domínio"), Cell(page, "Função"), Cell(page, "Até"), Cell(page, "Finalidade"), Cell(page, "Termo"), Text(Cell(page, "Situação"))));
    }

    [DatabaseFact]
    public async Task ExpiredGrantIsMarkedAsExpired()
    {
        await using var database = await SeededAsync();
        await GrantAsync(database, Person, Domain, Purpose, "now() - interval '20 days'", "current_date - 9");
        await GrantAsync(database, Person, Elsewhere, Purpose, "now() - interval '2 days'", "current_date + 30");
        await database.RunAsOwnerAsync($"UPDATE public.domain_grant SET revoked_at = now() WHERE domain_id = (SELECT id FROM public.domain WHERE name = '{Elsewhere}')");

        var page = await PageOfAsync(database, Person);

        var marks = Cells(page, "Situação").Select(Text).ToList();
        Assert.Equal([$"Revogada em {Shown(DateTime.UtcNow)}", $"Vencida em {Shown(DateTime.UtcNow.AddDays(-10))}"], marks.Order(StringComparer.Ordinal));
        Assert.DoesNotContain("Vigente", page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task AccountWithoutGrantsShowsAnEmptyList()
    {
        await using var database = await SeededAsync();
        await GrantAsync(database, Other, Domain, OtherPurpose, "now()", "current_date + 31");

        var page = await PageOfAsync(database, Person);

        var empty = Regex.Match(page, "aria-labelledby=\"concessoes-titulo\">.*?<div class=\"empty-state\"[^>]*>(?<inner>.*?)</div>", RegexOptions.Singleline, Timeout);
        Assert.Equal("Nenhuma concessão", Text(empty.Groups["inner"].Value));
        Assert.Empty(Cells(page, "Domínio"));
        Assert.All(new[] { Domain, Elsewhere, OtherPurpose, "Conceda", "Solicite", "peça" }, said => Assert.DoesNotContain(said, page, StringComparison.Ordinal));
    }

    [DatabaseFact]
    public async Task AccountShowsNoOtherPersonsGrant()
    {
        await using var database = await SeededAsync();
        await GrantAsync(database, Person, Domain, Purpose, "now()", "current_date + 31");
        await GrantAsync(database, Other, Elsewhere, OtherPurpose, "now()", "current_date + 31");

        var page = await PageOfAsync(database, Person);

        Assert.Equal([Domain], Cells(page, "Domínio"));
        Assert.All(new[] { Elsewhere, OtherPurpose, Other }, said => Assert.DoesNotContain(said, page, StringComparison.Ordinal));
    }

    private static string Shown(DateTime day) => day.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static string Cell(string page, string column) => Assert.Single(Cells(page, column));

    private static IEnumerable<string> Headers(string page) =>
        Regex.Matches(page, "data-header=\"(?<column>[^\"]+)\"", RegexOptions.None, Timeout).Select(match => match.Groups["column"].Value).Distinct();

    private static IEnumerable<string> Cells(string page, string column) =>
        Regex.Matches(page, $"data-header=\"{column}\"[^>]*>(?<cell>.*?)</t[hd]>", RegexOptions.Singleline, Timeout).Select(match => match.Groups["cell"].Value.Trim());

    private static string Text(string html) => Regex.Replace(Regex.Replace(html, "<span[^>]*aria-hidden=\"true\"[^>]*>.*?</span>|<[^>]+>", string.Empty, RegexOptions.Singleline, Timeout), "\\s+", " ", RegexOptions.None, Timeout).Trim();

    private static async Task<ScratchDatabase> SeededAsync()
    {
        var database = await ScratchDatabase.MigratedAsync();
        await database.RunAsOwnerAsync(
            $"INSERT INTO public.domain (name) VALUES ('{Domain}'), ('{Elsewhere}')",
            $"INSERT INTO public.person (name, function_name) VALUES ('{Person}', 'Avaliação'), ('{Other}', 'Anotação')");
        return database;
    }

    private static Task GrantAsync(ScratchDatabase database, string person, string domain, string purpose, string from, string until) =>
        database.RunAsOwnerAsync(
            "INSERT INTO public.domain_grant (person_id, domain_id, granted_at, expires_at, purpose, term_reference, function_name) "
            + $"SELECT p.id, d.id, {from}, ({until})::timestamptz, '{purpose}', '{Term}', 'Anotação' FROM public.person p, public.domain d WHERE p.name = '{person}' AND d.name = '{domain}'");

    [SuppressMessage("Reliability", "CA2000", Justification = "The source lives until the host that takes it is let go, both at the end of the method.")]
    private static async Task<string> PageOfAsync(ScratchDatabase database, string person)
    {
        await using var source = NpgsqlDataSource.Create(database.AppConnectionString);
        var id = (await new PersonRegistry(source).IdOfAsync(person, Token))!.Value;
        await using var host = await SessionedHost.StartAsync(services => services.AddSingleton<DomainGrants>(new RegisteredDomainGrants(source)), AccountScreensEndpoint.Map, Token);
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(ScreenPaths.Account, UriKind.Relative));
        request.Headers.Accept.ParseAdd("text/html");
        using var answer = await host.SendAsync(request, host.Sessions.Open(id), encrypted: true, Token);
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        return WebUtility.HtmlDecode(await answer.Content.ReadAsStringAsync(Token));
    }
}
