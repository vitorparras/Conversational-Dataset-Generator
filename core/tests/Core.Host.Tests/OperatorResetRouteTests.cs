using System.Net;
using Core.Host.Endpoints;
using Core.Persistence.People;
using Microsoft.AspNetCore.Builder;

namespace Core.Host.Tests;

/// <summary>
/// The reset of the password of another person has the access of the administration (issue 110, CA-2): the routes declare it, and whoever entered with no function that reaches them gets the
/// answer of a route that does not exist, the same status and the same body, for the confirmation as for the reset, which then resets nothing.
/// </summary>
public sealed class OperatorResetRouteTests
{
    private const string Missing = "/zqx-nao-existe-6000";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void ResetRequiresAdministration()
    {
        var declared = MappedRoutes.Read().Where(route => route.Pattern == ScreenPaths.OperatorReset).ToList();

        Assert.Equal<string>(["GET", "POST"], declared.Select(route => route.Method).Order(StringComparer.Ordinal));
        Assert.All(declared, route => Assert.Equal<string>([PersonFunctions.Administration], route.Access?.Functions ?? []));
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("POST")]
    public async Task WhoEnteredWithNoFunctionThatReachesTheResetGetsTheAnswerOfARouteThatDoesNotExist(string method)
    {
        await using var host = await SessionedHost.StartAsync(
            services => services,
            routes =>
            {
                ScreenGate.Use((IApplicationBuilder)routes);
                OperatorResetEndpoint.Map(routes);
            },
            Token);
        var identifier = host.SeedSession();

        using var refused = await host.SendAsync(Request(method, OperatorResetEndpoint.Of(7)), identifier, encrypted: true, Token);
        using var missing = await host.SendAsync(Request(method, Missing), identifier, encrypted: true, Token);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (refused.StatusCode, missing.StatusCode));
        Assert.Equal(await missing.Content.ReadAsByteArrayAsync(Token), await refused.Content.ReadAsByteArrayAsync(Token));
    }

    private static HttpRequestMessage Request(string method, string route)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), new Uri(route, UriKind.Relative));
        request.Headers.Accept.ParseAdd("text/html,application/xhtml+xml;q=0.9,*/*;q=0.8");
        if (method == "POST")
        {
            request.Content = new FormUrlEncodedContent([]);
        }

        return request;
    }
}
