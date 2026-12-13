using System.Globalization;
using System.Net;
using Core.Host.Domains;
using Core.Host.Endpoints;
using Core.Host.Operators;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Sessions;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Core.Host.Tests.Domains;

/// <summary>
/// The daily warning of a grant ending (#596, #113 CA-3), run by the service of the root over a database of its own: the curator who granted by the screen, and curates the domain still,
/// sees, in the own notices, whose access to which domain and function ends on which day, since when it holds and for which purpose (#1286), with the way to renew it. The lead is the
/// one of Grants:NoticeLead and not the longest term: a grant whose end is at the lead warns, one a day beyond it warns nobody.
/// </summary>
[Trait("Category", "Database")]
public sealed class GrantEndingServiceTests
{
    private const string Domain = "zqx-dominio-aviso";
    private const string Curator = "zqx-curadora-aviso";
    private const string Grantee = "zqx-anotadora-aviso";
    private const string Far = "zqx-anotadora-longe";
    private const string Purpose = "zqx-finalidade: revisar o lote piloto";
    private const int LeadDays = 7;
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task GrantorIsWarnedBeforeTheEnd()
    {
        await using var database = await ScratchDatabase.MigratedAsync();
        await database.RunAsOwnerAsync(
            $"INSERT INTO public.domain (name) VALUES ('{Domain}')",
            $"INSERT INTO public.person (name, function_name) VALUES ('{Curator}', 'Curadoria do acervo'), ('{Grantee}', 'Anotação'), ('{Far}', 'Anotação')",
            "INSERT INTO public.domain_grant (person_id, domain_id, expires_at, purpose, term_reference, function_name) SELECT p.id, d.id, current_date + 60, "
            + $"'{Purpose}', 'ZQX-TERMO-0001', 'Curadoria do acervo' FROM public.person p, public.domain d WHERE p.name = '{Curator}' AND d.name = '{Domain}'",
            Grant(Grantee, $"current_date + {LeadDays}"),
            Grant(Far, $"current_date + {LeadDays + 1}"));
        await using var source = NpgsqlDataSource.Create(database.AppConnectionString);
        var notices = new PersonNotices(source);
        var curator = (await new PersonRegistry(source).IdOfAsync(Curator, Token))!.Value;

        await using var startup = new ServiceCollection().AddSingleton(source).BuildServiceProvider();
        await using var root = new ServiceCollection().AddSingleton(startup).AddSingleton(TimeProvider.System).AddLogging().BuildServiceProvider();
        var values = new Dictionary<string, string>
        {
            [GrantLimitsConfiguration.MaximumDaysPath] = "90",
            [GrantLimitsConfiguration.NoticeLeadPath] = LeadDays.ToString(CultureInfo.InvariantCulture),
        };

        using (var service = GrantEndingService.Of(root, values))
        {
            await service.StartAsync(Token);
            await UntilWarnedAsync(notices, curator);
            await service.StopAsync(Token);
        }

        var page = await NoticesPageAsync(source, curator);
        var lastDay = DateTime.UtcNow.AddDays(LeadDays - 1).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        var since = DateTime.UtcNow.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        Assert.Contains($"O acesso de {Grantee} a {Domain} como Anotação termina em {lastDay}. Vale desde {since}, para a finalidade: {Purpose}.", page, StringComparison.Ordinal);
        Assert.Contains($"Para renovar, abra <a href=\"{ScreenPaths.Grants}\">Concessões</a>.", page, StringComparison.Ordinal);
        Assert.DoesNotContain(Far, page, StringComparison.Ordinal);
    }

    private static string Grant(string person, string until) =>
        "INSERT INTO public.domain_grant (person_id, domain_id, expires_at, purpose, term_reference, function_name, granted_by_person) "
        + $"SELECT p.id, d.id, ({until})::timestamptz, '{Purpose}', 'ZQX-TERMO-0002', 'Anotação', c.id FROM public.person p, public.domain d, public.person c "
        + $"WHERE p.name = '{person}' AND d.name = '{Domain}' AND c.name = '{Curator}'";

    private static async Task UntilWarnedAsync(PersonNotices notices, long curator)
    {
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(Token);
        patience.CancelAfter(Patience);
        while ((await notices.UnreadAsync(curator, patience.Token)).Count == 0)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100), patience.Token);
        }
    }

    private static async Task<string> NoticesPageAsync(NpgsqlDataSource source, long curator)
    {
        var staff = new OperatorAdministration(
            new PersonRegistry(source),
            new PersonCredentials(source, new PasswordDerivation(1)),
            new SessionStore(new SessionLifetimes(TimeSpan.FromMinutes(30), TimeSpan.FromHours(8)), TimeProvider.System),
            new PersonNotices(source));
        await using var host = await SessionedHost.StartAsync(services => services.AddSingleton(staff), NoticeScreensEndpoint.Map, Token);
        using var answer = await host.GetAsync(ScreenPaths.Notices, host.Sessions.Open(curator), encrypted: true, Token);
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        return WebUtility.HtmlDecode(await answer.Content.ReadAsStringAsync(Token));
    }
}
