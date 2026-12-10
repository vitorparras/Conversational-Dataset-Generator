using System.Net;
using Core.Host.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Core.Host.Tests;

/// <summary>
/// The host serves no description of its routes (escopo na issue #1116): the addresses where one is usually served reach no endpoint of the host the composition maps,
/// even with a live session, and answer the 404 of a route that does not exist. The description lives in the documentation, written by <see cref="JsonRoutesDocumentTests"/>.
/// </summary>
public sealed class DocumentationRoutesTests
{
    [Theory]
    [InlineData("/openapi/v1.json")]
    [InlineData("/openapi.json")]
    [InlineData("/swagger")]
    public async Task NoRouteOfDocumentationIsServed(string route)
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

        using var response = await host.SendAsync(new HttpRequestMessage(HttpMethod.Get, new Uri(route, UriKind.Relative)), host.SeedSession(), encrypted: true, cancellationToken);

        Assert.Equal((HttpStatusCode.NotFound, null), (response.StatusCode, reached?.DisplayName));
    }
}
