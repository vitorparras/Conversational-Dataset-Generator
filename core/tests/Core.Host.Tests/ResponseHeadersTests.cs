using System.Net;
using Core.Host.Screens;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace Core.Host.Tests;

/// <summary>
/// Every answer of the host carries what it asks of the browser (issue #1133): the policy of content, which loads nothing from another origin and lets no page
/// frame it, no guessing of the kind of content, no address sent onward, and the encrypted channel kept; a refusal of the gate carries them as an answer of a route does.
/// No cache keeps any answer (issue #1223): a route, a refusal, an address that leads nowhere and a file the host serves all say no-store.
/// </summary>
public sealed class ResponseHeadersTests
{
    internal const string Policy =
        "default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self'; img-src 'self'; form-action 'self'; base-uri 'none'; frame-ancestors 'none'";

    private const string Answered = "/ZQX-resposta-1133";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AnAnswerOfARouteCarriesEveryHeader()
    {
        await using var host = await StartAsync();

        using var answer = await host.GetAsync(Answered, host.SeedSession(), encrypted: true, Token);

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        AssertHeaders(answer);
    }

    [Fact]
    public async Task ARefusalOfTheGateCarriesEveryHeader()
    {
        await using var host = await StartAsync();

        using var answer = await host.GetAsync(Answered, identifier: null, encrypted: true, Token);

        Assert.Equal(HttpStatusCode.Unauthorized, answer.StatusCode);
        AssertHeaders(answer);
    }

    [Fact]
    public async Task AnAddressThatLeadsNowhereCarriesEveryHeader()
    {
        await using var host = await StartAsync();

        using var answer = await host.GetAsync("/ZQX-nenhuma-1223", host.SeedSession(), encrypted: true, Token);

        Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode);
        AssertHeaders(answer);
    }

    [Theory]
    [InlineData("/robots.txt")]
    [InlineData("/sitemap.xml")]
    public async Task AFileAScannerAsksForCarriesEveryHeader(string route)
    {
        await using var host = await StartAsync();

        using var answer = await host.GetAsync(route, identifier: null, encrypted: true, Token);

        // The host serves no such file and a scanner asks for no page, so the gate lets it pass to a 404 (a page asked would go to the entry with 303).
        Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode);
        AssertHeaders(answer);
    }

    [Fact]
    public async Task AFileOfTheScreensCarriesEveryHeader()
    {
        await using var host = await StartAsync();

        using var answer = await host.GetAsync(ScreenAssets.StyleRoute, identifier: null, encrypted: true, Token);

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        AssertHeaders(answer);
    }

    /// <summary>The value each header must carry, each once.</summary>
    internal static void AssertHeaders(HttpResponseMessage answer)
    {
        Assert.Equal([Policy], answer.Headers.GetValues("Content-Security-Policy"));
        Assert.Equal(["nosniff"], answer.Headers.GetValues("X-Content-Type-Options"));
        Assert.Equal(["no-referrer"], answer.Headers.GetValues("Referrer-Policy"));
        Assert.Equal(["max-age=31536000"], answer.Headers.GetValues("Strict-Transport-Security"));
        Assert.Equal(["no-store"], answer.Headers.GetValues("Cache-Control"));
    }

    private static void MapRoutes(IEndpointRouteBuilder routes)
    {
        _ = routes.MapGet(Answered, () => "ZQX-OK-1133");
        ScreenAssets.Map(routes);
    }

    private static Task<SessionedHost> StartAsync() =>
        SessionedHost.StartAsync(services => services, MapRoutes, Token, TransportSecurity.Map);
}
