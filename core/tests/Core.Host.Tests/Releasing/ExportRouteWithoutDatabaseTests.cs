using System.Net;
using Core.Annotation;
using Core.Host.Endpoints;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Core.Host.Tests.Releasing;

/// <summary>The screens of the request to export in a host with no database.</summary>
public sealed class ExportRouteWithoutDatabaseTests
{
    [Theory]
    [InlineData(ScreenPaths.Releases)]
    [InlineData(ScreenPaths.ReleaseNew)]
    [InlineData(ScreenPaths.TamperingDecision)]
    [InlineData("/exportacoes/1")]
    [InlineData("/exportacoes/1/aprovacao")]
    [InlineData("/exportacoes/1/aprovar")]
    [InlineData("/exportacoes/1/historico")]
    [InlineData("/exportacoes/1/recusar")]
    public async Task HostSaysItCannot(string route)
    {
        var token = TestContext.Current.CancellationToken;
        await using var host = await SessionedHost.StartAsync(services => services.AddSingleton(new TaxonomiesInForce()), Map, token);

        using var read = await host.GetAsync(route, host.Sessions.Open(7), encrypted: true, token);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, read.StatusCode);
    }

    [Fact]
    public async Task HostSaysItCannotRecordATampering()
    {
        var token = TestContext.Current.CancellationToken;
        await using var host = await SessionedHost.StartAsync(services => services, Map, token);

        using var sent = await host.PostAsync(ScreenPaths.Tampering, "{}", host.Sessions.Open(7), token);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, sent.StatusCode);
    }

    private static void Map(IEndpointRouteBuilder routes)
    {
        ReleaseScreensEndpoint.Map(routes);
        TamperingEndpoint.Map(routes);
    }
}
