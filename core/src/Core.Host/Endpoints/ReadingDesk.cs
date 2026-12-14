using Core.Persistence.Content;
using Core.Persistence.Content.Reading;
using Core.Persistence.Domains;
using Core.Platform.Keys;
using Npgsql;

namespace Core.Host.Endpoints;

/// <summary>
/// What the screen of reading an item to annotate reads (issue 126): the outline of its material, which holds no text, and the pseudonymized texts of a block, opened all or nothing
/// under the grant of the person who reads, each reading recorded in the chain before any text is opened.
/// </summary>
internal sealed class ReadingDesk
{
    private readonly IServiceProvider startup;
    private readonly NpgsqlDataSource source;
    private readonly DomainListing domains;

    private ReadingDesk(IServiceProvider startup, NpgsqlDataSource source)
    {
        this.startup = startup;
        this.source = source;
        domains = new DomainListing(source);
    }

    internal static ReadingDesk Of(IServiceProvider provider)
    {
        var startup = provider.GetRequiredService<ServiceProvider>();
        return startup.GetService<NpgsqlDataSource>() is { } source ? new ReadingDesk(startup, source) : null!;
    }

    /// <summary>The identifier of the domain with the name given, as the active domain of the person names it; none when no domain has the name.</summary>
    internal Task<int?> DomainIdOfAsync(string name, CancellationToken cancellationToken) => GrantedDomains.IdOfAsync(domains, name, cancellationToken);

    /// <summary>The outline of the material of the item; none when the domain holds no accepted item of that identifier.</summary>
    internal Task<MaterialOutline?> OutlineAsync(long reader, int domainId, long itemId, CancellationToken cancellationToken) =>
        new MaterialOutlineReader(source).ReadAsync(ContentActor.Person(reader), domainId, itemId, cancellationToken);

    /// <summary>How many times the person opened the texts of the items given, which a page posts back so that a post sent again reads nothing.</summary>
    internal Task<long> ReadingsAsync(long reader, int domainId, IReadOnlyList<long> items, CancellationToken cancellationToken) =>
        new ItemReadings(source).CountAsync(ContentActor.Person(reader), domainId, items, cancellationToken);

    /// <summary>The texts of the items given, opened all or nothing; none when the key cannot be read, and then nothing was read.</summary>
    internal async Task<BlockRead?> OpenAsync(long reader, int domainId, IReadOnlyList<long> items, CancellationToken cancellationToken)
    {
        if (startup.GetService<IMasterKeySource>() is not { } keys)
        {
            return null;
        }

        using var reading = await keys.ReadAsync(cancellationToken).ConfigureAwait(false);
        if (reading.Failure is not null)
        {
            return null;
        }

        var content = CompositionRoot.ContentOf(reading, await RegisteredLabels.ReadAsync(source, cancellationToken).ConfigureAwait(false));
        return await CompositionRoot.MaterialReaderOf(source, content).OpenAsync(ContentActor.Person(reader), domainId, items, cancellationToken).ConfigureAwait(false);
    }
}
