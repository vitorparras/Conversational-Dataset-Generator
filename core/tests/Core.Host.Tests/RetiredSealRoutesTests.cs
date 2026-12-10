using System.Net;
using Core.Host.Endpoints;
using Microsoft.AspNetCore.Builder;

namespace Core.Host.Tests;

/// <summary>
/// The routes of JSON of the seal of the manual situation are retired (#1116): the screen of the seal issues and confirms it, so the composition maps neither, and either asked for with a live
/// session is answered as an address that does not exist.
/// </summary>
public sealed class RetiredSealRoutesTests
{
    public static TheoryData<string, string> Retired => new() { { "GET", "/custody/seal" }, { "POST", "/custody/seal/confirmation" } };

    [Theory]
    [MemberData(nameof(Retired))]
    public async Task ARetiredRouteOfTheSealIsNotMappedAndAskedWithALiveSessionIsA404AsOfARouteThatDoesNotExist(string method, string route)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await SessionedHost.StartAsync(
            services => services,
            routes =>
            {
                ScreenGate.Use((IApplicationBuilder)routes);
                SealScreensEndpoint.Map(routes);
            },
            cancellationToken);
        var identifier = host.SeedSession();

        using var retired = await host.SendAsync(new HttpRequestMessage(new HttpMethod(method), new Uri(route, UriKind.Relative)), identifier, encrypted: true, cancellationToken);
        using var missing = await host.SendAsync(new HttpRequestMessage(new HttpMethod(method), new Uri("/zqx-nao-existe-1116", UriKind.Relative)), identifier, encrypted: true, cancellationToken);

        Assert.DoesNotContain(MappedRoutes.Read(), mapped => mapped.Method == method && mapped.Pattern == route);
        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (retired.StatusCode, missing.StatusCode));
        Assert.Equal(await missing.Content.ReadAsByteArrayAsync(cancellationToken), await retired.Content.ReadAsByteArrayAsync(cancellationToken));
    }
}
