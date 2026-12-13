using System.Globalization;
using System.Net;
using Core.Host.Domains;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Persistence.Tests.Fixtures;
using Microsoft.Extensions.Time.Testing;
using static Core.Host.Tests.Domains.GrantScreensWorld;

namespace Core.Host.Tests.Domains;

/// <summary>
/// The situation of each grant in the list of the grants: the filters of the address keep only their grants, a value the list does not know is said and shows every grant, a renewal
/// is told apart from a revocation, and "Vence em breve" holds from the first instant after the end of the term to the last one inside the days of notice, and only there.
/// </summary>
[Trait("Category", "Database")]
public sealed class GrantListSituationTests
{
    private const string Late = "zqx-pessoa-c";
    private const string Later = "zqx-pessoa-d";

    [DatabaseFact]
    public async Task SituationTheListDoesNotKnowIsSaidAndEveryGrantIsShown()
    {
        await using var database = await SeededAsync();
        await using var host = await HostAsync(database);
        await host.GrantAsOwnerAsync(Annotator, "Anotação", DateOnly.FromDateTime(DateTime.UtcNow).AddDays(30));

        var unknown = await host.PageAsync(Curator, $"{ScreenPaths.Grants}?{GrantsScreen.SituationKey}=vigente");
        var known = await host.PageAsync(Curator, $"{ScreenPaths.Grants}?{GrantsScreen.SituationKey}={GrantsScreen.InForceState}");

        Assert.Contains("id=\"filtro-desconhecido\">O filtro do endereço não é uma situação desta lista, por isso ela mostra todas.", unknown, StringComparison.Ordinal);
        Assert.Matches($"(?s)>{Annotator}</th>(?:(?!</tr>).)*Vigente</span>", unknown);
        Assert.DoesNotContain("(filtro em uso)", unknown, StringComparison.Ordinal);
        Assert.DoesNotContain("filtro-desconhecido", known, StringComparison.Ordinal);
        Assert.Contains("(filtro em uso)", known, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task InForceAndRevokedFiltersKeepOnlyTheirGrants()
    {
        await using var database = await SeededAsync();
        await using var host = await HostAsync(database);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await host.GrantAsOwnerAsync(Annotator, "Anotação", today.AddDays(30));
        await host.GrantAsOwnerAsync(Newcomer, "Anotação", today.AddDays(60));
        await database.RunAsOwnerAsync(
            $"INSERT INTO public.domain_grant (person_id, domain_id, granted_at, expires_at, purpose, term_reference, function_name) SELECT p.id, d.id, now() - interval '20 days', now() - interval '10 days', 'zqx-finalidade', 'ZQX-TERMO-3', 'Anotação' FROM public.person p, public.domain d WHERE p.name = '{Annotator}' AND d.name = '{Domain}'");
        using var revoked = await host.PostAsync(ScreenPaths.GrantRevokeOf(await host.InForceIdAsync(Newcomer)), []);

        var inForce = await host.PageAsync(Curator, $"{ScreenPaths.Grants}?{GrantsScreen.SituationKey}={GrantsScreen.InForceState}");
        var revokedOnly = await host.PageAsync(Curator, $"{ScreenPaths.Grants}?{GrantsScreen.SituationKey}={GrantsScreen.RevokedState}");

        Assert.Equal(HttpStatusCode.SeeOther, revoked.StatusCode);
        Assert.Matches($"(?s)>{Annotator}</th>(?:(?!</tr>).)*Vigente</span>", inForce);
        Assert.DoesNotContain("Vencida</span>", inForce, StringComparison.Ordinal);
        Assert.DoesNotContain($">{Newcomer}</th>", inForce, StringComparison.Ordinal);
        Assert.Matches($"(?s)>{Newcomer}</th>(?:(?!</tr>).)*Revogada em {GrantLine.Shown(today)}</span>", revokedOnly);
        Assert.DoesNotContain($">{Annotator}</th>", revokedOnly, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task RenewedGrantIsShownRenewedAndIsNotAmongTheRevoked()
    {
        await using var database = await SeededAsync();
        await using var host = await HostAsync(database);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await host.GrantAsOwnerAsync(Annotator, "Anotação", today.AddDays(10));
        var until = today.AddDays(40).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        using var renewed = await host.PostAsync(ScreenPaths.GrantRenewOf(await host.InForceIdAsync(Annotator)), [new(GrantRefusal.UntilField, until)]);

        var all = await host.PageAsync(Curator, ScreenPaths.Grants);
        var revokedOnly = await host.PageAsync(Curator, $"{ScreenPaths.Grants}?{GrantsScreen.SituationKey}={GrantsScreen.RevokedState}");

        Assert.Equal(HttpStatusCode.SeeOther, renewed.StatusCode);
        Assert.Matches($"(?s)>{Annotator}</th>(?:(?!</tr>).)*Renovada em {GrantLine.Shown(today)}</span>", all);
        Assert.DoesNotContain("Revogada em", all, StringComparison.Ordinal);
        Assert.DoesNotContain($">{Annotator}</th>", revokedOnly, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task EndsSoonHoldsFromJustAfterTheEndToTheLastInstantOfTheDaysOfNotice()
    {
        await using var database = await SeededAsync();
        var now = new DateTimeOffset(DateTime.UtcNow.Date.AddDays(1), TimeSpan.Zero);
        await database.RunAsOwnerAsync($"INSERT INTO public.person (name, function_name) VALUES ('{Late}', 'Anotação'), ('{Later}', 'Anotação')");
        foreach (var (person, expires) in new[] { (Annotator, now), (Newcomer, now.AddSeconds(1)), (Late, now.AddDays(LeadDays)), (Later, now.AddDays(LeadDays).AddSeconds(1)) })
        {
            await database.RunAsOwnerAsync(
                $"INSERT INTO public.domain_grant (person_id, domain_id, granted_at, expires_at, purpose, term_reference, function_name) SELECT p.id, d.id, now() - interval '1 day', '{expires:O}', 'zqx-finalidade', 'ZQX-TERMO-4', 'Anotação' FROM public.person p, public.domain d WHERE p.name = '{person}' AND d.name = '{Domain}'");
        }

        await using var host = await HostAsync(database, new FakeTimeProvider(now));
        var page = await host.PageAsync(Curator, ScreenPaths.Grants);

        Assert.Matches($"(?s)>{Annotator}</th>(?:(?!</tr>).)*Vencida</span>", page);
        Assert.Matches($"(?s)>{Newcomer}</th>(?:(?!</tr>).)*Vence em breve</span>", page);
        Assert.Matches($"(?s)>{Late}</th>(?:(?!</tr>).)*Vence em breve</span>", page);
        Assert.Matches($"(?s)>{Later}</th>(?:(?!</tr>).)*Vigente</span>", page);
    }
}
