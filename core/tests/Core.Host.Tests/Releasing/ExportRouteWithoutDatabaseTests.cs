using System.Net;
using Core.Annotation;
using Core.Host.Endpoints;
using Microsoft.Extensions.DependencyInjection;

namespace Core.Host.Tests.Releasing;

/// <summary>The screens of the request to export in a host with no database.</summary>
public sealed class ExportRouteWithoutDatabaseTests
{
    [Theory]
    [InlineData(ScreenPaths.Releases)]
    [InlineData(ScreenPaths.ReleaseNew)]
    [InlineData("/exportacoes/1")]
    [InlineData("/exportacoes/1/aprovacao")]
    [InlineData("/exportacoes/1/aprovar")]
    [InlineData("/exportacoes/1/recusar")]
    public async Task HostSaysItCannot(string route)
    {
        var token = TestContext.Current.CancellationToken;
        await using var host = await SessionedHost.StartAsync(services => services.AddSingleton(new TaxonomiesInForce()), ReleaseScreensEndpoint.Map, token);

        using var read = await host.GetAsync(route, host.Sessions.Open(7), encrypted: true, token);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, read.StatusCode);
    }
}
