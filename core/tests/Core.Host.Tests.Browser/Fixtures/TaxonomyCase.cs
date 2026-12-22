using System.Diagnostics.CodeAnalysis;
using Core.Annotation;
using Core.Host.Endpoints;
using Core.Persistence.Content;
using Core.Persistence.Domains;
using Core.Persistence.Tests.Fixtures;
using Core.Tests.Support.Annotation;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Core.Host.Tests.Browser.Fixtures;

/// <summary>
/// The case of the screen of the taxonomy with the real route over one domain whose synthetic file the check of the start loads and writes, and a person of the annotation granted it.
/// </summary>
internal static class TaxonomyCase
{
    /// <summary>The domain granted, whose taxonomy is the synthetic file of the same name.</summary>
    public const string Granted = "zqx-domain-a";

    /// <summary>The person of the annotation.</summary>
    public const string Annotator = "zqx-anotacao-taxonomia";

    public static ScreenParts Parts() => new()
    {
        Services = (services, _) => services
            .AddSingleton<DomainGrants>(provider => new RegisteredDomainGrants(provider.GetRequiredService<NpgsqlDataSource>()))
            .AddSingleton(provider => new DomainListing(provider.GetRequiredService<NpgsqlDataSource>()))
            .AddSingleton(provider => new TaxonomyVersions(provider.GetRequiredService<NpgsqlDataSource>()))
            .AddSingleton(new TaxonomiesInForce()),
        Screens = CodebookScreensEndpoint.Map,
        Prepare = database => database.RunAsOwnerAsync($"INSERT INTO public.domain (name) VALUES ('{Granted}')"),
        Finish = async host =>
        {
            var source = host.Services.GetRequiredService<NpgsqlDataSource>();
            var check = new TaxonomyCheck(
                CodebookParts.DomainsOf(source), TaxonomyFiles.Folder, CodebookParts.RecorderOf(source, new ReversalCase.SyntheticKey()), host.Services.GetRequiredService<TaxonomiesInForce>());
            _ = await check.RunAsync(CancellationToken.None);
            var annotator = await host.AddPersonAsync(Annotator, "Anotação", CancellationToken.None);
            await SeededGrants.GrantAsync(host.Database, annotator, Granted, "Anotação");
        },
    };
}

/// <summary>The host of the screen of the taxonomy, started once for the tests of a class and discarded with it.</summary>
[SuppressMessage("Design", "CA1515", Justification = "xunit builds the class fixture and the public test classes take it in their constructors.")]
public sealed class TaxonomyHostFixture : IAsyncLifetime
{
    private ScreenHost? host;

    internal ScreenHost Host => host ?? throw new InvalidOperationException("The host of the taxonomy was not started.");

    public async ValueTask InitializeAsync() => host = await ScreenHost.StartAsync(TaxonomyCase.Parts(), CancellationToken.None);

    public async ValueTask DisposeAsync()
    {
        if (host is not null)
        {
            await host.DisposeAsync();
        }
    }
}
