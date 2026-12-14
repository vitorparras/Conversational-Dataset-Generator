using System.Net;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;

namespace Core.Tests.Integration.Hosts;

/// <summary>
/// The grants at the built host, as the launch assembles it over a real database: a person of the curation granted a domain opens the list of the grants of the domain of work, which
/// the host can only answer when its launch registered the desk of the grants.
/// </summary>
[Trait("Category", "Database")]
public sealed class GrantsProcessTests
{
    private const string Domain = "zqx-dominio-concessoes";

    [DatabaseFact]
    public async Task TheHostAsLaunchedListsTheGrantsOfTheDomainOfWork()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await AuthenticatedHost.StartAsync(new HostSetup { Function = PersonFunctions.Curation }, cancellationToken);
        await host.RunAsSuperuserAsync(
            $"INSERT INTO public.domain (name) VALUES ('{Domain}'); "
            + "INSERT INTO public.domain_grant (person_id, domain_id, expires_at, purpose, term_reference, function_name) "
            + "SELECT p.id, d.id, now() + interval '30 days', 'zqx-finalidade: os testes', 'zqx-termo/1', p.function_name FROM public.person p, public.domain d "
            + $"WHERE p.name = '{host.Name}' AND d.name = '{Domain}'",
            cancellationToken);

        using var response = await host.GetAsync("/concessoes", cancellationToken);
        var page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(cancellationToken));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains($"<h1>Concessões de {Domain}</h1>", page, StringComparison.Ordinal);
    }
}
