using System.Net;
using Core.Host.Endpoints;
using Core.Host.Operators;
using Core.Host.Screens;
using Core.Persistence.Custody;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Sessions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace Core.Host.Tests.Operators;

/// <summary>
/// The link of a reset is the way in of the person, so it leads to the public address the installation declares (decision 0079): a request that names another host, through the real
/// route of the reset, gets a link on the address declared and nothing of the host it named.
/// </summary>
[Trait("Category", "Database")]
public sealed class ResetLinkAddressTests
{
    private const string Declared = "https://cdg.example/nucleo";
    private const string Forged = "zqx-forjado.example";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task AForgedHostDoesNotChangeTheLink()
    {
        await using var database = await ScratchDatabase.MigratedAsync();
        await using var source = NpgsqlDataSource.Create(database.AppConnectionString);
        var registry = new PersonRegistry(source);
        var administrator = await NewPersonAsync(registry, PersonFunctions.Administration);
        var subject = await NewPersonAsync(registry, PersonFunctions.Curation);
        var staff = new OperatorAdministration(
            registry,
            new PersonCredentials(source, new PasswordDerivation(1)),
            new SessionStore(new SessionLifetimes(TimeSpan.FromMinutes(30), TimeSpan.FromHours(8)), TimeProvider.System),
            new PersonNotices(source));
        await using var host = await SessionedHost.StartAsync(
            services => services.AddSingleton(new ServiceCollection().BuildServiceProvider()).AddSingleton(staff)
                .AddSingleton(new DomainListing(source)).AddSingleton<DomainGrants>(new RegisteredDomainGrants(source))
                .AddSingleton(provider => new CredentialReset(
                    new PasswordResetLinks(source, new PasswordDerivation(1), TimeSpan.FromHours(1), TimeProvider.System),
                    new PersonEmails(source),
                    provider.GetRequiredService<SessionStore>(),
                    new ResetMail(null, (_, _) => Task.CompletedTask, NullLoggerFactory.Instance),
                    PasswordDefineEndpoint.LinkPageOf(new Uri(Declared)))),
            routes =>
            {
                ScreenGate.Use((IApplicationBuilder)routes);
                OperatorResetEndpoint.Map(routes);
            },
            Token);
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(OperatorResetEndpoint.Of(subject), UriKind.Relative)) { Content = new FormUrlEncodedContent([new(OperatorResetScreen.SeenKey, "0")]) };
        request.Headers.Host = Forged;
        request.Headers.Accept.ParseAdd("text/html");

        using var answer = await host.SendAsync(request, host.Sessions.Open(administrator), encrypted: true, Token);
        var page = WebUtility.HtmlDecode(await answer.Content.ReadAsStringAsync(Token));

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Contains($"{Declared}{ScreenPaths.LinkDefine}?{PasswordDefineScreen.CodeKey}=", page, StringComparison.Ordinal);
        Assert.DoesNotContain(Forged, page, StringComparison.Ordinal);
    }

    private static async Task<long> NewPersonAsync(PersonRegistry registry, string function)
    {
        var made = await registry.CreateAsync(new NewPerson($"zqx-pessoa-{Guid.NewGuid():N}", function), CustodyAuthor.System, Token);
        Assert.Equal(PersonOutcome.Done, made.Outcome);
        return made.PersonId!.Value;
    }
}
