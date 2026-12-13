using System.Net;
using Core.Host.Domains;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Persistence.Tests.Fixtures;
using static Core.Host.Tests.Domains.GrantScreensWorld;

namespace Core.Host.Tests.Domains;

/// <summary>
/// The screens of the grants (#601, #114, #113 CA-5): behind the real gate, only the curation with the domain of work granted reaches them; a grant missing a field, or longer than the
/// maximum configured, is said at its field and writes nothing; a revocation ends every session of the person; the list keeps the expired and the revoked, with no content of material.
/// </summary>
[Trait("Category", "Database")]
public sealed class GrantScreensRouteTests
{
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
}
