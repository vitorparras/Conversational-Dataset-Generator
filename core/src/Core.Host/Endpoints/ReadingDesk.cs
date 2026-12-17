using Core.Persistence.Content;
using Core.Persistence.Content.Assigning;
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
    private readonly Assignments assignments;

    private ReadingDesk(IServiceProvider startup, NpgsqlDataSource source, TimeProvider time)
    {
        this.startup = startup;
        this.source = source;
        domains = new DomainListing(source);
        assignments = new Assignments(source, time);
    }

    internal static ReadingDesk Of(IServiceProvider provider)
    {
        var startup = provider.GetRequiredService<ServiceProvider>();
        return startup.GetService<NpgsqlDataSource>() is { } source ? new ReadingDesk(startup, source, provider.GetRequiredService<TimeProvider>()) : null!;
    }

    /// <summary>The identifier of the domain with the name given, as the active domain of the person names it; none when no domain has the name.</summary>
    internal Task<int?> DomainIdOfAsync(string name, CancellationToken cancellationToken) => GrantedDomains.IdOfAsync(domains, name, cancellationToken);

    /// <summary>The outline of the material of the item; none when the item is not assigned to the person or the domain holds no accepted item of that identifier.</summary>
    internal async Task<MaterialOutline?> OutlineAsync(long reader, int domainId, long itemId, CancellationToken cancellationToken) =>
        await assignments.IsMineAsync(domainId, reader, itemId, cancellationToken).ConfigureAwait(false)
            ? await new MaterialOutlineReader(source).ReadAsync(ContentActor.Person(reader), domainId, itemId, cancellationToken).ConfigureAwait(false)
            : null;

    /// <summary>How many times the person opened the texts of the items given, which a page posts back so that a post sent again reads nothing.</summary>
    internal Task<long> ReadingsAsync(long reader, int domainId, IReadOnlyList<long> items, CancellationToken cancellationToken) =>
        new ItemReadings(source).CountAsync(ContentActor.Person(reader), domainId, items, cancellationToken);

    /// <summary>The name of the cookie of the draft of the person and the item; none when the key cannot be read.</summary>
    internal async Task<string?> DraftCookieAsync(long reader, long item, CancellationToken cancellationToken)
    {
        if (startup.GetService<IMasterKeySource>() is not { } keys)
        {
            return null;
        }

        using var reading = await keys.ReadAsync(cancellationToken).ConfigureAwait(false);
        return reading.Failure is null ? DraftCookie.NameOf(CompositionRoot.DerivationOf(reading), reader, item) : null;
    }

    /// <summary>
    /// The texts of the items given, opened all or nothing, as items that do not exist when one of them is not assigned to the person; none when the key cannot be read, and then
    /// nothing was read.
    /// </summary>
    internal async Task<BlockRead?> OpenAsync(long reader, int domainId, IReadOnlyList<long> items, CancellationToken cancellationToken)
    {
        if (!await assignments.AreMineAsync(domainId, reader, items, cancellationToken).ConfigureAwait(false))
        {
            return new BlockRead { Outcome = ContentReadOutcome.NotFound };
        }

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
