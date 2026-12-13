using System.Diagnostics.CodeAnalysis;
using Core.Host.Endpoints;
using Core.Persistence.Domains;
using Core.Persistence.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Core.Host.Tests.Browser.Fixtures;

/// <summary>
/// The case of the screen of the progress with the real route over one domain with <see cref="CollectionCase.Items"/> items and one batch, and a person of the evaluation granted it: with the
/// limit of the small slice at four, the items with text and their total are too small to show while the empty conditions and the batches, which are never cut, show their counts, so the
/// page holds both kinds of cell.
/// </summary>
internal static class ProgressCase
{
    /// <summary>The domain granted.</summary>
    public const string Granted = "zqx-dominio-andamento";

    /// <summary>The person of the evaluation.</summary>
    public const string Evaluator = "zqx-avaliacao-andamento";

    public static ScreenParts Parts() => new()
    {
        Services = (services, _) => services
            .AddSingleton<DomainGrants>(provider => new RegisteredDomainGrants(provider.GetRequiredService<NpgsqlDataSource>()))
            .AddSingleton(provider => new DomainListing(provider.GetRequiredService<NpgsqlDataSource>()))
            .AddSingleton(provider => new ProgressDesk(provider.GetRequiredService<NpgsqlDataSource>(), new Dictionary<string, int>(StringComparer.Ordinal) { [Granted] = 4 })),
        Screens = ProgressScreensEndpoint.Map,
        Prepare = async database =>
        {
            await database.RunAsOwnerAsync([$"INSERT INTO public.domain (name) VALUES ('{Granted}')", .. SeededBatches.Statements(1)]);
            await database.RunAsOwnerAsync(CollectionCase.ItemsOf(1, CollectionCase.Items));
        },
        Finish = async host =>
        {
            var evaluator = await host.AddPersonAsync(Evaluator, "Avaliação", CancellationToken.None);
            await host.Database.RunAsOwnerAsync(SeededGrants.Granting(evaluator, 1, "Avaliação"));
        },
    };
}

/// <summary>The host of the screen of the progress, started once for the tests of a class and discarded with it.</summary>
[SuppressMessage("Design", "CA1515", Justification = "xunit builds the class fixture and the public test classes take it in their constructors.")]
public sealed class ProgressHostFixture : IAsyncLifetime
{
    private ScreenHost? host;

    internal ScreenHost Host => host ?? throw new InvalidOperationException("The host of the progress was not started.");

    public async ValueTask InitializeAsync() => host = await ScreenHost.StartAsync(ProgressCase.Parts(), CancellationToken.None);

    public async ValueTask DisposeAsync()
    {
        if (host is not null)
        {
            await host.DisposeAsync();
        }
    }
}
