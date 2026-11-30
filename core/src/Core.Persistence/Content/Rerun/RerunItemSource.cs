using System.Data;
using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Sealing;
using Core.Persistence.Custody.Chain;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Rerun;

/// <summary>
/// What the rerun reads of an item: the sealed columns of the item and of its map, and the items of its batch, in the transaction; then, before the transaction of the rerun, the same
/// opened by the reader, each with its event of the system recorded first (issue 958).
/// </summary>
internal static class RerunItemSource
{
    /// <summary>The item not emptied, sealed; none when it was emptied.</summary>
    internal static Task<List<StoredItem>> ReadAsync(CustodyScope scope, long itemId, CancellationToken cancellationToken) =>
        RowsAsync(scope, (ContentQueries.ReadResanitizationSource, [new("id", NpgsqlDbType.Bigint, itemId)]), Stored, cancellationToken);

    /// <summary>The items of the batch of the item, in the order they came in, each with its map; no text.</summary>
    internal static async Task<RerunBatch> LayoutAsync(CustodyScope scope, long itemId, CancellationToken cancellationToken)
    {
        var rows = await RowsAsync(scope, (ContentQueries.ReadRerunBatch, [new("id", NpgsqlDbType.Bigint, itemId)]), row => (Item: new RerunBatchItem(
            row.GetInt64(0), row.GetBoolean(1), row.IsDBNull(2) ? null : row.GetInt64(2)), Conversation: row.GetBoolean(3)), cancellationToken).ConfigureAwait(false);
        return new RerunBatch(rows is [var first, ..] && first.Conversation, [.. rows.Select(row => row.Item)]);
    }

    /// <summary>
    /// What the item holds, opened by the reader in the order raw text, occurrences, sanitized text and map, each with its event; none when one of them is no longer there or did not
    /// open, unrecorded when the chain did not record its reading.
    /// </summary>
    internal static async Task<(RerunSource? Source, bool Unrecorded)> OpenedAsync(
        ConversationReading reading, (long ItemId, StoredItem Stored, RerunBatch Layout) item, CancellationToken cancellationToken)
    {
        var (itemId, stored, layout) = item;
        List<(ProtectedColumn Column, long RowId)> columns = [(ContentColumns.RawText, itemId), (ContentColumns.Occurrences, itemId), (ContentColumns.SanitizedText, itemId)];
        if (stored.MapId is { } mapId)
        {
            columns.Add((ContentColumns.Entries, mapId));
        }

        var opened = new List<string?>(columns.Count);
        foreach (var (column, rowId) in columns)
        {
            var read = await reading.OpenedAsync(column, rowId, cancellationToken).ConfigureAwait(false);
            if (read.Outcome is not (ContentReadOutcome.Read or ContentReadOutcome.Empty))
            {
                return (null, read.Outcome == ContentReadOutcome.NotRecorded);
            }

            opened.Add(read.Text);
        }

        return opened[0] is not { } raw ? (null, false) : (new RerunSource(raw, opened[1] is { } decided ? OccurrenceJson.Read(decided) : null, opened[2], stored.Version)
        {
            ItemId = itemId,
            Map = opened is [_, _, _, { } entries] ? MapEntryJson.Read(entries) : null,
            Layout = layout,
            Reading = reading,
            Sealed = stored,
        }, false);
    }

    /// <summary>What the item holds, sealed, in the columns of the statement.</summary>
    private static StoredItem Stored(IDataRecord row)
    {
        var at = 0;
        T? Next<T>()
            where T : class => row.IsDBNull(at++) ? null : (T)row.GetValue(at - 1);
        var item = new StoredItem(Next<byte[]>()!, Next<byte[]>(), Next<byte[]>(), Next<string>(), new ContentKey(row.GetInt32(at++), Next<byte[]>()!));
        var entries = Next<byte[]>();
        return entries is null ? item : item with { Entries = entries, MapKey = new ContentKey(row.GetInt32(at), (byte[])row.GetValue(at + 1)), MapId = row.GetInt64(at + 2) };
    }

    /// <summary>What the item holds, sealed, with the key of its text, and the entries of its map, sealed, with their key and the id of the map, none when it is not pseudonymized.</summary>
    internal sealed record StoredItem(byte[] Raw, byte[]? Occurrences, byte[]? Sanitized, string? Version, ContentKey Key)
    {
        internal byte[]? Entries { get; init; }

        internal ContentKey? MapKey { get; init; }

        internal long? MapId { get; init; }

        /// <summary>Whether the item read again holds the same sealed bytes, version, keys and map.</summary>
        internal bool Same(StoredItem again) =>
            Bytes(Raw, again.Raw) && Bytes(Occurrences, again.Occurrences) && Bytes(Sanitized, again.Sanitized) && string.Equals(Version, again.Version, StringComparison.Ordinal)
            && SameKey(Key, again.Key) && Bytes(Entries, again.Entries) && MapId == again.MapId && SameKey(MapKey, again.MapKey);

        private static bool Bytes(byte[]? held, byte[]? again) => held is null ? again is null : again is not null && held.AsSpan().SequenceEqual(again);

        private static bool SameKey(ContentKey? held, ContentKey? again) =>
            held is null ? again is null : again is not null && held.Epoch == again.Epoch && held.Wrapped.Span.SequenceEqual(again.Wrapped.Span);
    }
}
