using System.Diagnostics.CodeAnalysis;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Persistence.Domains;
using Core.Persistence.Ingestion;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Core.Host.Tests.Browser.Fixtures;

/// <summary>
/// The case of the screen of the stock (issue 611) with the real route over two domains, with <see cref="Listed"/> items with content in the first, one page and one more, which everyone
/// who enters is granted, and one in the second, which nobody is.
/// </summary>
internal static class CollectionCase
{
    /// <summary>The domain granted, the first.</summary>
    public const string Granted = "zqx-dominio-acervo";

    /// <summary>How many items the case of the progress holds in its domain.</summary>
    public const int Items = 3;

    /// <summary>How many items the first domain of this case holds: a page of the stock and one more, so the list has a second page.</summary>
    public const int Listed = CollectionScreen.Size + 1;

    private const string Other = "zqx-dominio-alheio";

    public static ScreenParts Parts() => new()
    {
        Services = (services, _) => services.AddSingleton<DomainGrants>(new FirstGranted())
            .AddSingleton(provider => new DomainListing(provider.GetRequiredService<NpgsqlDataSource>()))
            .AddSingleton(provider => new ItemListing(provider.GetRequiredService<NpgsqlDataSource>())),
        Screens = CollectionScreensEndpoint.Map,
        Prepare = async database =>
        {
            await database.RunAsOwnerAsync([$"INSERT INTO public.domain (name) VALUES ('{Granted}'), ('{Other}')", .. SeededBatches.Statements(1, 2)]);
            await database.RunAsOwnerAsync(ItemsOf(1, Listed));
            await database.RunAsOwnerAsync(ItemsOf(2, 1));
        },
        // The database reads a domain only for a person with a grant in force there (#115): the curation holds it in the domain granted alone.
        Finish = static started => SeededGrants.GrantAsync(started.Database, started.CuratorId, Granted, PersonFunctions.Curation),
    };

    // An item holds a pseudonymized text only with a map of its own written in the same transaction, which the batch of statements is; each domain writes in a transaction of its own.
    internal static string[] ItemsOf(int domain, int count) =>
    [
        $"SELECT set_config('app.actor', 'system:copy', true), set_config('app.domain', '{domain}', true)",
        ItemTexts.VersionRow(domain),
        "INSERT INTO content.item_text (domain_id, batch_id, raw_text, sanitized_text, pseudonymized_text, dek_epoch, dek_wrapped, sanitization_version, sanitization_trail, "
        + $"sanitization_counts) SELECT {domain}, {domain}, '\x01', '\x02', '\x05', 1, '\x03', '{ItemTexts.Version}', '\x04', '{{0}}' FROM generate_series(1, {count})",
        "INSERT INTO content.reversal_map (domain_id, batch_id, item_id, entries, dek_epoch, dek_wrapped) "
        + $"SELECT domain_id, batch_id, id, '\x06', 1, '\x07' FROM content.item_text WHERE domain_id = {domain}",
    ];

    /// <summary>The first domain granted to whoever enters; the function still decides what the gate opens.</summary>
    private sealed class FirstGranted : DomainGrants
    {
        internal override Task<IEnumerable<string>> GrantedToAsync(long entered, CancellationToken cancellationToken) => Task.FromResult(Enumerable.Repeat(Granted, 1));
    }
}

/// <summary>The host of the screen of the stock, started once for the tests of a class and discarded with it.</summary>
[SuppressMessage("Design", "CA1515", Justification = "xunit builds the class fixture and the public test classes take it in their constructors.")]
public sealed class CollectionHostFixture : IAsyncLifetime
{
    private ScreenHost? host;

    internal ScreenHost Host => host ?? throw new InvalidOperationException("The host of the stock was not started.");

    public async ValueTask InitializeAsync() => host = await ScreenHost.StartAsync(CollectionCase.Parts(), CancellationToken.None);

    public async ValueTask DisposeAsync()
    {
        if (host is not null)
        {
            await host.DisposeAsync();
        }
    }
}
