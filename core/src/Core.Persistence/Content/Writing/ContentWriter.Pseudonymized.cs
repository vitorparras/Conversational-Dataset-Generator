using System.Data;
using System.Data.Common;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Chain.Parameters;
using Npgsql;
using NpgsqlTypes;

namespace Core.Persistence.Content.Writing;

/// <summary>
/// The writing of pseudonymized items: a group of items, their maps and their markers in one serializable transaction, or nothing; and the markers of a conversation held for its batch
/// before its first item, all of them or none.
/// </summary>
public sealed partial class ContentWriter
{
    private const NpgsqlDbType TextArray = (NpgsqlDbType)((int)NpgsqlDbType.Array + (int)NpgsqlDbType.Text);
    private const NpgsqlDbType BooleanArray = (NpgsqlDbType)((int)NpgsqlDbType.Array + (int)NpgsqlDbType.Boolean);

    /// <summary>
    /// Adds a group of pseudonymized items to an open batch of the domain, each with the map that reverses it, the markers it holds and the event of its clearance, in one transaction: the
    /// texts and the maps are sealed, the markers are held in clear in the installation for the batch. When another batch holds some marker already, nothing is written and the markers taken
    /// are named; a marker the batch holds, won by an earlier message of the same conversation, is the item's too (0057).
    /// </summary>
    /// <param name="writer">Who the transaction of the writing acts for.</param>
    /// <param name="domainId">The domain the items belong to.</param>
    /// <param name="group">The batch and the texts of the items.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public Task<PseudonymizedWrite> AddPseudonymizedItemsAsync(ContentActor writer, int domainId, NewItemGroup group, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(group);
        group.At(null);
        protectedContent.RequireLabel(ContentColumns.ItemKey, domainId);
        protectedContent.RequireLabel(ContentColumns.MapKey, domainId);
        List<PendingItem> pending = [];
        foreach (var item in group.Items)
        {
            group.At(pending.Count);
            pending.Add(Sealed(domainId, group.BatchId, item));
        }

        group.At(null);
        return WriteAsync(
            (writer, domainId, IsolationLevel.Serializable), transaction => WriteInAsync(new GroupWriting(transaction, domainId, group, pending), cancellationToken), cancellationToken);
    }

    /// <summary>
    /// Holds for the batch the markers drawn for its conversation, before any item of it is written, in one transaction: all of them, or none when another batch holds some, which are
    /// named for the conversation to be drawn again without them (0057). A marker the batch holds already is held still.
    /// </summary>
    /// <param name="writer">Who the transaction of the writing acts for.</param>
    /// <param name="domainId">The domain of the batch.</param>
    /// <param name="batchId">The batch the conversation came in with.</param>
    /// <param name="markers">The markers the swap gave the items of the conversation.</param>
    /// <param name="cancellationToken">Cancels the reservation.</param>
    public Task<IReadOnlyList<string>> ReserveMarkersAsync(ContentActor writer, int domainId, long batchId, IReadOnlyList<string> markers, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(markers);
        string[] given = [.. markers];
        return WriteAsync<IReadOnlyList<string>>(
            (writer, domainId, IsolationLevel.Serializable),
            async transaction =>
            {
                var kept = await HeldAsync(transaction, domainId, batchId, given, cancellationToken).ConfigureAwait(false);
                List<string> taken = [.. given.Where(marker => !kept.Contains(marker))];
                if (taken.Count == 0)
                {
                    await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
                }

                return taken;
            },
            cancellationToken);
    }

    private PendingItem Sealed(int domainId, long batchId, NewItemText item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.Pseudonymized is null || item.Map is not { } map)
        {
            throw new ArgumentException("A pseudonymized item comes with its text and its map.", nameof(item));
        }

        if (map.Any(entry => entry.Destination != OccurrenceDestination.Pseudonymize))
        {
            throw new ArgumentException("Only an occurrence to pseudonymize becomes an entry of the map.", nameof(item));
        }

        using var itemSealing = protectedContent.Begin(ContentColumns.ItemKey, domainId);
        using var mapSealing = protectedContent.Begin(ContentColumns.MapKey, domainId);
        var entries = mapSealing.Seal(ContentColumns.Entries, MapEntryJson.Write(map));
        var held = map.GroupBy(entry => entry.Marker, StringComparer.Ordinal).Select(same => new HeldMarker(same.Key, same.Any(entry => entry.Author))).ToList();
        return new PendingItem(ItemParameters(batchId, item, itemSealing), () => [Batch(batchId), Bytes("entries", entries), .. KeyOf(mapSealing)], held)
        {
            ClearedFor = item.Sanitization?.Version,
        };
    }

    /// <summary>
    /// The items, then their maps and the markers held in the installation; a marker passed over rolls everything back, and the markers of the items come next, before their clearances.
    /// </summary>
    private static async Task<PseudonymizedWrite> WriteInAsync(GroupWriting on, CancellationToken cancellationToken)
    {
        var inserted = await SendAsync(on, statements => InsertAll(on, statements), cancellationToken).ConfigureAwait(false);
        List<long> ids = [.. inserted.Select(rows => (long)rows[0])];
        var answered = await SendAsync(on, statements => MapAndHold(on, ids, statements), cancellationToken).ConfigureAwait(false);
        var taken = on.Pending.Zip(answered.Skip(ids.Count), (item, held) => item.Markers.Except(held.Cast<string>(), StringComparer.Ordinal).ToList()).ToList();
        if (taken.FindIndex(ofTheItem => ofTheItem.Count > 0) is >= 0 and var first)
        {
            on.Group.At(first);
            return new PseudonymizedWrite([], [.. taken.SelectMany(ofTheItem => ofTheItem)]);
        }

        _ = await SendAsync(on, statements => MarkAndClear(on, ids, statements), cancellationToken).ConfigureAwait(false);
        await on.Transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return new PseudonymizedWrite(ids, []);
    }

    private static async Task<List<List<object>>> SendAsync(GroupWriting on, Action<GroupStatements> fill, CancellationToken cancellationToken)
    {
        var batch = on.Transaction.CreateBatch();
        await using (batch.ConfigureAwait(false))
        {
            var statements = new GroupStatements(batch, on.Group.At);
            fill(statements);
            return await statements.RunAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static void InsertAll(GroupWriting on, GroupStatements statements)
    {
        foreach (var (at, item) in on.Pending.Index())
        {
            _ = statements.Add(at, ContentQueries.InsertItemText, [DomainOf(on.DomainId), .. item.Item()]);
        }
    }

    /// <summary>The map of every item, then, item by item, the markers the batch holds among the ones of the item, won now or before.</summary>
    private static void MapAndHold(GroupWriting on, List<long> ids, GroupStatements statements)
    {
        foreach (var (at, item) in on.Pending.Index())
        {
            _ = statements.Add(at, ContentQueries.InsertReversalMap, [DomainOf(on.DomainId), ItemOf(ids[at]), .. item.Map()]);
        }

        foreach (var (at, item) in on.Pending.Index())
        {
            _ = statements.Add(at, ContentQueries.InsertMarkersInUse, DomainOf(on.DomainId), Batch(on.Group.BatchId), MarkersOf(item.Markers));
        }
    }

    /// <summary>
    /// The markers of each item, then the clearance of each for the version it was written with, when it has one, and last the events, in the order of the items: the first event takes the
    /// link of the chain, so nothing else is written while another writing waits for it.
    /// </summary>
    private static void MarkAndClear(GroupWriting on, List<long> ids, GroupStatements statements)
    {
        foreach (var (at, item) in on.Pending.Index())
        {
            NpgsqlParameter authors = new("authors", BooleanArray) { Value = item.Held.Select(marker => marker.Author).ToArray() };
            _ = statements.Add(at, ContentQueries.InsertItemMarkers, DomainOf(on.DomainId), ItemOf(ids[at]), MarkersOf(item.Markers), authors);
        }

        var cleared = on.Pending.Index().Where(one => one.Item.ClearedFor is not null).ToList();
        foreach (var (at, item) in cleared)
        {
            _ = statements.Add(at, ContentQueries.InsertItemClearance, DomainOf(on.DomainId), ItemOf(ids[at]), Text("version", item.ClearedFor));
        }

        foreach (var (at, _) in cleared)
        {
            CustodyParameters.Bind(statements.Add(at, CustodyStatements.Append), CustodyEvent.ItemCleared(ids[at]));
        }
    }

    /// <summary>The markers the batch holds among the ones given, won now or before; the ones another batch holds are not among them.</summary>
    private static async Task<HashSet<string>> HeldAsync(ContentTransaction transaction, int domainId, long batchId, string[] markers, CancellationToken cancellationToken)
    {
        var command = transaction.CreateCommand(ContentQueries.InsertMarkersInUse);
        await using (command.ConfigureAwait(false))
        {
            _ = command.Parameters.Add(DomainOf(domainId));
            _ = command.Parameters.Add(Batch(batchId));
            _ = command.Parameters.Add(MarkersOf(markers));
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                return await HeldOfAsync(reader, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static async Task<HashSet<string>> HeldOfAsync(DbDataReader reader, CancellationToken cancellationToken)
    {
        var held = new HashSet<string>(StringComparer.Ordinal);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            _ = held.Add(reader.GetString(0));
        }

        return held;
    }

    private static NpgsqlParameter DomainOf(int domainId) => new("domain", NpgsqlDbType.Integer) { Value = domainId };

    private static NpgsqlParameter ItemOf(long itemId) => new("item", NpgsqlDbType.Bigint) { Value = itemId };

    private static NpgsqlParameter MarkersOf(string[] markers) => new("markers", TextArray) { Value = markers };

    private sealed record GroupWriting(ContentTransaction Transaction, int DomainId, NewItemGroup Group, List<PendingItem> Pending);

    /// <summary>What the transaction writes, sealed already: the parameters of the item and of the map, the markers the item holds, and the version the item is cleared for.</summary>
    private sealed record PendingItem(Func<NpgsqlParameter[]> Item, Func<NpgsqlParameter[]> Map, IReadOnlyList<HeldMarker> Held)
    {
        public string? ClearedFor { get; init; }

        public string[] Markers { get; } = [.. Held.Select(marker => marker.Marker)];
    }
}
