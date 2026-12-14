using System.Diagnostics.CodeAnalysis;
using System.Net;
using Core.Host.Endpoints;
using Core.Host.Operators;
using Core.Host.Screens;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Sessions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Core.Host.Tests.Custody;

/// <summary>
/// The screen of the custody behind the real gate over the registry the root binds (#1292): it shows the holder in force, and the holders that cannot be read now are a page that
/// says so, with 503, as a chain that cannot be read is.
/// </summary>
[Trait("Category", "Database")]
public sealed class CustodyScreenRouteTests
{
    private const string Browser = "text/html,application/xhtml+xml;q=0.9,*/*;q=0.8";
    private const string Administrator = "zqx-administracao-custodia";
    private const string Holder = "zqx-guarda-da-chave";

    [DatabaseFact]
    [SuppressMessage("Reliability", "CA2000", Justification = "The source lives until the host that takes it is let go, both at the end of the method.")]
    public async Task UnreadableHoldersAnswer503()
    {
        await using var database = await ScratchDatabase.MigratedAsync();
        await database.ExecuteAsSuperuserAsync(
            $"INSERT INTO public.person (name, function_name) VALUES ('{Administrator}', 'Administração técnica'), ('{Holder}', 'Administração técnica'); "
            + $"INSERT INTO public.custodian (role, person_id) SELECT 'key', id FROM public.person WHERE name = '{Holder}'");
        await using var source = NpgsqlDataSource.Create(database.AppConnectionString);
        await using var host = await SessionedHost.StartAsync(
            services => services
                .AddSingleton(new ServiceCollection().AddSingleton(source).BuildServiceProvider())
                .AddSingleton(new VerificationSchedule(TimeSpan.FromHours(1)))
                .AddSingleton(new SealDeclaration(SealSituation.External, null))
                .AddSingleton<SealWarningState>()
                .AddSingleton(provider => new ChainAlerts(null, (_, _) => Task.CompletedTask, provider.GetRequiredService<ILogger<ChainAlerts>>()))
                .AddSingleton(provider => new ChainVerificationService(provider))
                .AddSingleton(provider => new OperatorAdministration(
                    new PersonRegistry(source), new PersonCredentials(source, new PasswordDerivation(1)), provider.GetRequiredService<SessionStore>(), new PersonNotices(source)))
                .AddSingleton<DomainGrants>(new RegisteredDomainGrants(source)),
            routes =>
            {
                ScreenGate.Use((IApplicationBuilder)routes);
                ChainScreensEndpoint.Map(routes);
            },
            Token);
        var session = host.Sessions.Open((await new PersonRegistry(source).IdOfAsync(Administrator, Token))!.Value);

        var (readStatus, readPage) = await AskAsync(host, session);
        await database.ExecuteAsSuperuserAsync("REVOKE SELECT ON public.custodian FROM app");
        var (failedStatus, failedPage) = await AskAsync(host, session);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.ServiceUnavailable), (readStatus, failedStatus));
        Assert.Contains(Holder, readPage, StringComparison.Ordinal);
        Assert.Contains(ChainScreen.CouldNotRead, failedPage, StringComparison.Ordinal);
        Assert.DoesNotContain(ChainScreen.CouldNotRead, readPage, StringComparison.Ordinal);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<(HttpStatusCode Status, string Page)> AskAsync(SessionedHost host, string session)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(ScreenPaths.Chain, UriKind.Relative));
        request.Headers.Accept.ParseAdd(Browser);
        using var response = await host.SendAsync(request, session, encrypted: true, Token);
        return (response.StatusCode, WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Token)));
    }
}
