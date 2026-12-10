using System.Net;
using Core.Host.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Core.Host.Tests;

/// <summary>
/// A request that changes something is answered only when the browser says it came from the host itself (issue #1133): with any method but GET, a
/// <c>Sec-Fetch-Site</c> other than <c>same-origin</c> gets 403 and never reaches the route, the entry included; a GET, a request of the host itself and a client that
/// is no browser and so sends no such header go on. The host is stood through <see cref="TransportSecurity.Map"/>, the layer every host puts first.
/// </summary>
public sealed class CrossSiteGateTests
{
    private const string Act = "/ZQX-ato-1133";
    private const string Entry = "/ZQX-entrada-1133";
    private const string Reached = "ZQX-ALCANCADO-1133";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("cross-site")]
    [InlineData("same-site")]
    [InlineData("none")]
    public async Task AnActFromAnotherSiteIsRefusedWith403AndNeverReachesTheRoute(string site)
    {
        await using var host = await StartAsync();

        using var answer = await host.SendAsync(From(HttpMethod.Post, Act, site), host.SeedSession(), encrypted: true, Token);

        Assert.Equal((HttpStatusCode.Forbidden, string.Empty), (answer.StatusCode, await answer.Content.ReadAsStringAsync(Token)));
    }

    [Theory]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    [InlineData("PATCH")]
    public async Task EveryMethodButGetFromAnotherSiteIsRefused(string method)
    {
        await using var host = await StartAsync();

        using var answer = await host.SendAsync(From(new HttpMethod(method), Act, "cross-site"), host.SeedSession(), encrypted: true, Token);

        Assert.Equal(HttpStatusCode.Forbidden, answer.StatusCode);
    }

    [Fact]
    public async Task AnActFromAnotherSiteRefusedIsWrittenToTheLogWithTheMethodAndTheTemplateOfTheRoute()
    {
        using var log = new RecordedLog();
        await using var host = await StartAsync(log);

        using var answer = await host.SendAsync(From(HttpMethod.Post, Act, "cross-site"), host.SeedSession(), encrypted: true, Token);

        Assert.Equal([$"Warning: Acesso negado: CrossSite, POST {Act}"], log.Lines.Where(line => line.Contains("Acesso negado", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task TheEntryFromAnotherSiteIsRefusedBeforeAnySessionExists()
    {
        await using var host = await StartAsync();

        using var answer = await host.SendAsync(From(HttpMethod.Post, Entry, "cross-site"), identifier: null, encrypted: true, Token);

        Assert.Equal(HttpStatusCode.Forbidden, answer.StatusCode);
    }

    [Fact]
    public async Task AnActOfTheHostItselfReachesTheRoute()
    {
        await using var host = await StartAsync();

        using var answer = await host.SendAsync(From(HttpMethod.Post, Act, "same-origin"), host.SeedSession(), encrypted: true, Token);

        Assert.Equal((HttpStatusCode.OK, Reached), (answer.StatusCode, await answer.Content.ReadAsStringAsync(Token)));
    }

    [Fact]
    public async Task AGetFromAnotherSiteReachesTheRoute()
    {
        await using var host = await StartAsync();

        using var answer = await host.SendAsync(From(HttpMethod.Get, Act, "cross-site"), host.SeedSession(), encrypted: true, Token);

        Assert.Equal((HttpStatusCode.OK, Reached), (answer.StatusCode, await answer.Content.ReadAsStringAsync(Token)));
    }

    [Fact]
    public async Task AClientThatSendsNoSiteReachesTheRoute()
    {
        await using var host = await StartAsync();

        using var answer = await host.SendAsync(new HttpRequestMessage(HttpMethod.Post, new Uri(Act, UriKind.Relative)), host.SeedSession(), encrypted: true, Token);

        Assert.Equal((HttpStatusCode.OK, Reached), (answer.StatusCode, await answer.Content.ReadAsStringAsync(Token)));
    }

    private static HttpRequestMessage From(HttpMethod method, string route, string site)
    {
        var request = new HttpRequestMessage(method, new Uri(route, UriKind.Relative));
        request.Headers.Add("Sec-Fetch-Site", site);
        return request;
    }

    private static Task<SessionedHost> StartAsync(ILoggerProvider? log = null) =>
        SessionedHost.StartAsync(
            services => log is null ? services : services.AddSingleton(log),
            routes =>
            {
                _ = routes.MapMethods(Act, ["GET", "POST", "PUT", "DELETE", "PATCH"], () => Reached);
                _ = routes.MapPost(Entry, () => Reached).WithMetadata(new SessionOpen());
            },
            Token,
            TransportSecurity.Map);
}
