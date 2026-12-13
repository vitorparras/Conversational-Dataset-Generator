using System.Net;
using Core.Host.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Core.Host.Tests;

/// <summary>
/// The routes of JSON a screen replaced (#1116) are gone from the host the composition maps: asked with a live session, no endpoint is reached, whatever the function, and the answer
/// is the 404 of a route that does not exist.
/// </summary>
public sealed class RetiredJsonRoutesTests
{
    [Theory]
    [InlineData("GET", "/configuration")]
    [InlineData("GET", "/versions")]
    [InlineData("GET", "/account/sessions")]
    [InlineData("DELETE", "/account/sessions/zqx-sessao")]
    [InlineData("POST", "/account/password")]
    [InlineData("POST", "/ingestion/submissions")]
    [InlineData("GET", "/ingestion/gate")]
    [InlineData("GET", "/ingestion/batches")]
    [InlineData("GET", "/ingestion/batches/1")]
    [InlineData("POST", "/people")]
    public async Task ARetiredRouteAskedWithALiveSessionReachesNoEndpointAndAnswers404(string method, string route) =>
        Assert.Equal((HttpStatusCode.NotFound, null), await AskedAsync(method, route));

    /// <summary>The route that put the password of another person (#600) is gone: whoever administers resets by a link, and never chooses the password.</summary>
    [Fact]
    public async Task PasswordRouteOfAnotherPersonIsGone() => Assert.Equal((HttpStatusCode.NotFound, null), await AskedAsync("PUT", "/people/1/password"));

    private static async Task<(HttpStatusCode Status, string? Reached)> AskedAsync(string method, string route)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        Endpoint? reached = null;
        await using var host = await SessionedHost.StartAsync(
            services => services,
            routes => HostRoutes.Map((WebApplication)routes, RecognizerKind.Fake),
            cancellationToken,
            beforeGate: app => app.Use(async (context, next) =>
            {
                await next(context);
                reached = context.GetEndpoint();
            }));

        using var response = await host.SendAsync(new HttpRequestMessage(new HttpMethod(method), new Uri(route, UriKind.Relative)), host.SeedSession(), encrypted: true, cancellationToken);

        return (response.StatusCode, reached?.DisplayName);
    }
}
