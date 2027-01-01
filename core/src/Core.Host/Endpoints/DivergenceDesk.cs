using Core.Annotation;
using Core.Persistence.Content;
using Core.Persistence.Content.Arbitrating;
using Core.Persistence.Content.Reading;
using Core.Persistence.Domains;
using Npgsql;

namespace Core.Host.Endpoints;

/// <summary>
/// What the screens of the divergences read and write: what waits for the person, the two readings of one divergence without who made them, and the texts of the material of its item,
/// opened under the grant of the person, each reading recorded in the chain before any text is opened.
/// </summary>
internal sealed class DivergenceDesk
{
    private readonly IServiceProvider startup;
    private readonly NpgsqlDataSource source;
    private readonly DomainListing domains;
    private readonly Func<int, Taxonomy?> loaded;

    private DivergenceDesk(IServiceProvider startup, NpgsqlDataSource source, Func<int, Taxonomy?> loaded, TimeProvider time)
    {
        (this.startup, this.source, this.loaded, Time) = (startup, source, loaded, time);
        domains = new DomainListing(source);
        Divergences = new Divergences(source, time);
    }

    internal Divergences Divergences { get; }

    internal TimeProvider Time { get; }

    internal static DivergenceDesk Of(IServiceProvider provider)
    {
        var startup = provider.GetRequiredService<ServiceProvider>();
        return startup.GetService<NpgsqlDataSource>() is { } source
            ? new DivergenceDesk(startup, source, domainId => provider.GetRequiredService<TaxonomiesInForce>().Of(domainId)?.Taxonomy, provider.GetRequiredService<TimeProvider>())
            : null!;
    }

    /// <summary>The identifier of the domain with the name given, as the active domain of the person names it; none when no domain has the name.</summary>
    internal Task<int?> DomainIdOfAsync(string name, CancellationToken cancellationToken) => GrantedDomains.IdOfAsync(domains, name, cancellationToken);

    /// <summary>The taxonomy whose labels name what was read; none for a domain the start did not load.</summary>
    internal Taxonomy? InForce(int domainId) => loaded(domainId);

    /// <summary>The outline of the material of the item of a divergence the person already reached.</summary>
    internal Task<MaterialOutline?> OutlineAsync(long reader, int domainId, long itemId, CancellationToken cancellationToken) =>
        new MaterialOutlineReader(source).ReadAsync(ContentActor.Person(reader), domainId, itemId, cancellationToken);

    /// <summary>How many times the person opened the texts of the items given, of the material of the item of the divergence, which a page posts back so that a post sent again reads nothing;
    /// null without the grant.</summary>
    internal Task<long?> ReadingsAsync(long reader, int domainId, (IReadOnlyList<long> Items, long Target) asked, CancellationToken cancellationToken) =>
        new ItemReadings(source).CountAsync(ContentActor.Person(reader), domainId, asked.Items, asked.Target, cancellationToken);

    /// <summary>The texts of the items given, all of the material of a divergence the person already reached; none when the key cannot be read, and then nothing was read.</summary>
    internal Task<BlockRead?> OpenAsync(long reader, int domainId, IReadOnlyList<long> items, CancellationToken cancellationToken) =>
        ReadingDesk.BlockAsync((startup, source), reader, domainId, items, cancellationToken);
}
