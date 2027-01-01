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
    private readonly WorkList queue;

    internal ReadingDesk(IServiceProvider startup, NpgsqlDataSource source, WorkList queue)
    {
        this.startup = startup;
        this.source = source;
        this.queue = queue;
        domains = new DomainListing(source);
        assignments = new Assignments(source);
    }

    /// <summary>The identifier of the domain with the name given, as the active domain of the person names it; none when no domain has the name.</summary>
    internal Task<int?> DomainIdOfAsync(string name, CancellationToken cancellationToken) => GrantedDomains.IdOfAsync(domains, name, cancellationToken);

    /// <summary>The outline of the material of the item; none when the item is not in the queue of the person or the domain holds no accepted item of that identifier.</summary>
    internal async Task<MaterialOutline?> OutlineAsync(long reader, int domainId, long itemId, CancellationToken cancellationToken) =>
        (await ReachedAsync(reader, domainId, itemId, cancellationToken).ConfigureAwait(false)).Outline;

    /// <summary>The outline of the material of the item, as <see cref="OutlineAsync"/>, and how the item is in the queue of the person.</summary>
    internal async Task<(MaterialOutline? Outline, ItemReach Reach)> ReachedAsync(long reader, int domainId, long itemId, CancellationToken cancellationToken)
    {
        var reach = await queue.ReachAsync(domainId, reader, itemId, cancellationToken).ConfigureAwait(false);
        return reach == ItemReach.None
            ? (null, reach)
            : (await new MaterialOutlineReader(source).ReadAsync(ContentActor.Person(reader), domainId, itemId, cancellationToken).ConfigureAwait(false), reach);
    }

    /// <summary>The items, of the ones given, that are assigned to the person: of the material they read whole, the only ones they raise a doubt of.</summary>
    internal async Task<IReadOnlyList<long>> MineAmongAsync(long reader, int domainId, IEnumerable<long> items, CancellationToken cancellationToken)
    {
        // shortcut: one reading per item, of a block of four; read them in one statement if the block grows.
        List<long> mine = [];
        foreach (var item in items)
        {
            if (await assignments.IsMineAsync(domainId, reader, item, cancellationToken).ConfigureAwait(false))
            {
                mine.Add(item);
            }
        }

        return mine;
    }

    /// <summary>How many times the person opened the texts of the items given since they last recorded the target, which a page posts back so that a post sent again reads nothing; null without the grant.</summary>
    internal Task<long?> ReadingsAsync(long reader, int domainId, (IReadOnlyList<long> Items, long Target) asked, CancellationToken cancellationToken) =>
        new ItemReadings(source).CountAsync(ContentActor.Person(reader), domainId, asked.Items, asked.Target, cancellationToken);

    /// <summary>
    /// The texts of the items given, opened all or nothing, as items that do not exist when one of them is of a material with nothing assigned to the person; none when the key
    /// cannot be read, and then nothing was read.
    /// </summary>
    internal async Task<BlockRead?> OpenAsync(long reader, int domainId, IReadOnlyList<long> items, CancellationToken cancellationToken)
    {
        if (!await assignments.AreReachedAsync(domainId, reader, items, cancellationToken).ConfigureAwait(false))
        {
            return new BlockRead { Outcome = ContentReadOutcome.NotFound };
        }

        return await BlockAsync((startup, source), reader, domainId, items, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The texts of the items given, once the desk that asks knows the person reaches them; none when the key cannot be read, and then nothing was read.</summary>
    internal static async Task<BlockRead?> BlockAsync((IServiceProvider Startup, NpgsqlDataSource Source) from, long reader, int domainId, IReadOnlyList<long> items, CancellationToken cancellationToken)
    {
        var (startup, source) = from;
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
