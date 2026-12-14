using Core.Persistence.Custody;
using Core.Platform.Configuration;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Core.Host.Tests.Custody;

/// <summary>The root gives the screen of the chain the registry of the custodians over the source of the startup container, and none without a database (#1292).</summary>
public sealed class CustodianRootTests
{
    private const string Connection = "Host=localhost;Database=zqx;Username=zqx";

    [Fact]
    public async Task RootResolvesTheRegistryOnceWhenTheStartupContainerHoldsTheDataSource()
    {
        await using var source = NpgsqlDataSource.Create(Connection);
        await using var app = Composed(source);

        var first = app.Services.GetService<CustodianRegistry>();

        Assert.NotNull(first);
        Assert.Same(first, app.Services.GetService<CustodianRegistry>());
    }

    [Fact]
    public async Task RootResolvesNoRegistryWhenNoDatabaseWasDeclared()
    {
        await using var app = Composed(source: null);

        Assert.Null(app.Services.GetService<CustodianRegistry>());
    }

    [Fact]
    public void RootResolvesNoRegistryAndDoesNotThrowWhenTheHostHasNoStartupContainer()
    {
        var builder = CompositionRoot.ClosedBuilder(HostProcess.FreePlainAddress().GetLeftPart(UriPartial.Authority));
        CompositionRoot.Compose(builder, ClosedConfiguration.Load(new ConfigurationSchema([HostConfiguration.Section])).View, fileLog: null);
        using var services = builder.Services.BuildServiceProvider();

        Assert.Null(services.GetService<CustodianRegistry>());
    }

    private static WebApplication Composed(NpgsqlDataSource? source)
    {
        var startup = new ServiceCollection();
        _ = source is null ? startup : startup.AddSingleton(source);
        var builder = CompositionRoot.ClosedBuilder(HostProcess.FreePlainAddress().GetLeftPart(UriPartial.Authority));
        CompositionRoot.Compose(builder, ClosedConfiguration.Load(new ConfigurationSchema([HostConfiguration.Section])).View, fileLog: null);
        _ = builder.Services.AddSingleton(startup.BuildServiceProvider());
        return builder.Build();
    }
}
