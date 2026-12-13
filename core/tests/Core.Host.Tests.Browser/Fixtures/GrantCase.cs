using Core.Host.Domains;
using Core.Host.Endpoints;
using Core.Persistence.People;
using Core.Platform.Sessions;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Core.Host.Tests.Browser.Fixtures;

/// <summary>
/// The case of the screens of the grants (#601) behind the real gates: the curation holds <see cref="Domain"/> with the curation, and the domain holds one grant that ends within the lead,
/// one in force far from its end, one to revoke, one expired and one revoked, each to a person made up for the run, with the purpose <see cref="Purpose"/> the list never shows.
/// </summary>
internal static class GrantCase
{
    public const string Domain = "zqx-dominio-b";
    public const string Purpose = "zqx-finalidade: os testes";
    public const string EndsSoon = "zqx-pessoa-vence";
    public const string InForce = "zqx-pessoa-vigente";
    public const string ToRevoke = "zqx-pessoa-a-revogar";
    public const string Expired = "zqx-pessoa-vencida";
    public const string Revoked = "zqx-pessoa-revogada";
    public const string Newcomer = "zqx-pessoa-nova";
    public const int MaximumDays = 90;
    public const int NoticeLeadDays = 7;

    public static ScreenParts Parts { get; } = new()
    {
        Services = static (services, setup) => _ = services
            .AddSingleton<DomainGrants>(provider => new RegisteredDomainGrants(provider.GetRequiredService<NpgsqlDataSource>()))
            .AddSingleton(provider => new GrantDesk(
                provider.GetRequiredService<NpgsqlDataSource>(), provider.GetRequiredService<SessionStore>(), new GrantLimits(MaximumDays, NoticeLeadDays), TimeProvider.System)),
        Screens = GrantScreensEndpoint.Map,
        Prepare = static database => database.RunAsOwnerAsync($"INSERT INTO public.domain (name) VALUES ('{Domain}')"),
        Finish = FinishAsync,
    };

    private static async Task FinishAsync(ScreenHost started)
    {
        foreach (var person in new[] { EndsSoon, InForce, ToRevoke, Expired, Revoked, Newcomer })
        {
            _ = await started.AddPersonAsync(person, PersonFunctions.Accepted[0], CancellationToken.None);
        }

        await started.Database.RunAsOwnerAsync(
            Grant(started.Curator, PersonFunctions.Curation, "now()", "now() + interval '60 days'"),
            Grant(EndsSoon, "Anotação", "now()", "now() + interval '3 days'"),
            Grant(InForce, "Avaliação", "now()", "now() + interval '60 days'"),
            Grant(ToRevoke, "Anotação", "now()", "now() + interval '45 days'"),
            Grant(Expired, "Anotação", "now() - interval '20 days'", "now() - interval '10 days'"),
            Grant(Revoked, "Arbitragem", "now()", "now() + interval '30 days'"),
            $"UPDATE public.domain_grant SET revoked_at = now() WHERE person_id = (SELECT id FROM public.person WHERE name = '{Revoked}')");
    }

    private static string Grant(string person, string function, string from, string until) =>
        "INSERT INTO public.domain_grant (person_id, domain_id, granted_at, expires_at, purpose, term_reference, function_name) "
        + $"SELECT p.id, d.id, {from}, {until}, '{Purpose}', 'zqx-termo/1', '{function}' "
        + $"FROM public.person p, public.domain d WHERE p.name = '{person}' AND d.name = '{Domain}'";
}
