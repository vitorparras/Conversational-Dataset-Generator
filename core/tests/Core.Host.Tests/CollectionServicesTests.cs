using System.Net;
using Core.Host.Endpoints;
using Core.Host.Operators;
using Core.Persistence.Domains;
using Core.Persistence.Ingestion;
using Core.Persistence.People;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Core.Host.Tests;

/// <summary>What the screen of the stock asks of the host: the stock, the domains and the names of who submitted, and nothing of what administers the people.</summary>
public sealed class CollectionServicesTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task StockIsShownByAHostThatDoesNotAdministerPeople()
    {
        await using var source = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d");
        await using var host = await HostAsync(source, new PersonRegistry(source));

        using var answer = await host.GetAsync(ScreenPaths.Collection, host.SeedSession(), encrypted: true, Token);

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
    }

    [Fact]
    public async Task StockIsUnavailableWithoutTheNamesOfWhoSubmitted()
    {
        await using var source = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d");
        await using var host = await HostAsync(source, null);

        using var answer = await host.GetAsync(ScreenPaths.Collection, host.SeedSession(), encrypted: true, Token);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, answer.StatusCode);
    }

    // No gate stands before the route, so no domain is of work and the list is empty with nothing asked of the database.
    private static Task<SessionedHost> HostAsync(NpgsqlDataSource source, PersonRegistry? people) =>
        SessionedHost.StartAsync(
            services => services
                .AddSingleton<OperatorAdministration>(_ => null!)
                .AddSingleton<PersonRegistry>(_ => people!)
                .AddSingleton(new ItemListing(source))
                .AddSingleton(new DomainListing(source)),
            CollectionScreensEndpoint.Map,
            Token);
}
