using System.Data;
using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Sealing;
using Core.Persistence.Custody.Chain;
using Npgsql;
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
        RowsAsync(scope, ContentQueries.ReadResanitizationSource, [new("id", NpgsqlDbType.Bigint, itemId)], Stored, cancellationToken);

    /// <summary>The items of the batch of the item, in the order they came in, each with its map; no text.</summary>
    internal static async Task<RerunBatch> LayoutAsync(CustodyScope scope, long itemId, CancellationToken cancellationToken)
    {
        var rows = await RowsAsync(scope, ContentQueries.ReadRerunBatch, [new("id", NpgsqlDbType.Bigint, itemId)], row => (Item: new RerunBatchItem(
            row.GetInt64(0), row.GetBoolean(1), row.IsDBNull(2) ? null : row.GetInt64(2)), Conversation: row.GetBoolean(3)), cancellationToken).ConfigureAwait(false);
        return new RerunBatch(rows is [var first, ..] && first.Conversation, [.. rows.Select(row => row.Item)]);
    }

    /// <summary>
    /// What the item holds, read before the transaction for the answer to be prepared from, with its batch, and opened with an event of the system for each column; none when it was
    /// emptied or does not open, and unrecorded when the chain did not record a reading, which writes nothing of the rerun.
    /// </summary>
    internal static async Task<(RerunSource? Source, bool Unrecorded)> BeforeAsync(
        NpgsqlDataSource dataSource, ProtectedContentReader reader, RerunHold hold, TimeProvider time, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Of(SystemWork.SanitizationRerun), hold.DomainId, IsolationLevel.ReadCommitted, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var scope = transaction.AsCustodyScope();
            if (await ReadAsync(scope, hold.ItemId, cancellationToken).ConfigureAwait(false) is not [{ } stored])
            {
                return (null, false);
            }

            var layout = await LayoutAsync(scope, hold.ItemId, cancellationToken).ConfigureAwait(false);
            var reading = new ConversationReading(reader.ReadAsync, hold.DomainId);
            Task<ContentReadResult> HeldAsync(CancellationToken token) =>
                reader.ReadHeldSanitizedAsync(hold.DomainId, hold.ItemId, hold.Entry, hold.Until, time.GetUtcNow(), token);
            return await OpenedAsync(reading, HeldAsync, hold.ItemId, stored, layout, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>What refuses the item before anything opens: the loss declared of the key of its raw text or of its map, or a label the installation does not hold.</summary>
    internal static async Task<ContentReadResult?> RefusalAsync((NpgsqlDataSource DataSource, ProtectedContent Content) store, StoredItem stored, CancellationToken cancellationToken) =>
        await SealedValueRefusal.OfAsync(store.DataSource, store.Content, stored.Raw, stored.Key, cancellationToken).ConfigureAwait(false)
        ?? (stored.Entries is { } entries
            ? await SealedValueRefusal.OfAsync(store.DataSource, store.Content, entries, stored.MapKey!, cancellationToken).ConfigureAwait(false)
            : null);

    /// <summary>
    /// What the item holds, opened by the reader in the order raw text, occurrences, sanitized text and map, each with its event; none when one of them is no longer there or did not
    /// open, unrecorded when the chain did not record its reading. The sanitized text, cleared or not, is opened by the reading of the held item, apart from the batch, to compare.
    /// </summary>
    private static async Task<(RerunSource? Source, bool Unrecorded)> OpenedAsync(
        ConversationReading reading, Func<CancellationToken, Task<ContentReadResult>> held, long itemId, StoredItem stored, RerunBatch layout, CancellationToken cancellationToken)
    {
        List<(ProtectedColumn Column, long RowId)> columns = [(ContentColumns.RawText, itemId), (ContentColumns.Occurrences, itemId), (ContentColumns.SanitizedText, itemId)];
        if (stored.MapId is { } mapId)
        {
            columns.Add((ContentColumns.Entries, mapId));
        }

        var opened = new List<string?>(columns.Count);
        foreach (var (column, rowId) in columns)
        {
            var read = await (column == ContentColumns.SanitizedText ? held(cancellationToken) : reading.OpenedAsync(column, rowId, cancellationToken)).ConfigureAwait(false);
            if (read.Outcome is not (ContentReadOutcome.Read or ContentReadOutcome.Empty))
            {
                return (null, read.Outcome == ContentReadOutcome.NotRecorded);
            }

            opened.Add(read.Text);
        }

        if (opened is not [{ } raw, var decided, var sanitized, ..])
        {
            return (null, false);
        }

        var entries = opened.Count > 3 ? opened[3] : null;

        return (new RerunSource(raw, decided is null ? null : OccurrenceJson.Read(decided), sanitized, stored.Version)
        {
            ItemId = itemId,
            Map = entries is null ? null : MapEntryJson.Read(entries),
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
        if (Next<byte[]>() is not { } entries)
        {
            return item;
        }

        var mapKey = new ContentKey(row.GetInt32(at++), Next<byte[]>()!);
        return item with { Entries = entries, MapKey = mapKey, MapId = row.GetInt64(at) };
    }

    /// <summary>What the item holds, sealed, with the key of its text, and the entries of its map, sealed, with their key and the id of the map, none when it is not pseudonymized.</summary>
    internal sealed record StoredItem(byte[] Raw, byte[]? Occurrences, byte[]? Sanitized, string? Version, ContentKey Key)
    {
        internal byte[]? Entries { get; init; }

        internal ContentKey? MapKey { get; init; }

        internal long? MapId { get; init; }

        /// <summary>Whether the item read again holds the same sealed bytes, version, keys and map.</summary>
        internal bool Same(StoredItem again) => SameText(again) && SameMap(again);

        private bool SameText(StoredItem again) =>
            Bytes(Raw, again.Raw) && Bytes(Occurrences, again.Occurrences) && Bytes(Sanitized, again.Sanitized) && SameKey(Key, again.Key);

        private bool SameMap(StoredItem again) =>
            string.Equals(Version, again.Version, StringComparison.Ordinal) && Bytes(Entries, again.Entries) && MapId == again.MapId && SameKey(MapKey, again.MapKey);

        private static bool Bytes(byte[]? held, byte[]? again) => held is null ? again is null : again is not null && held.AsSpan().SequenceEqual(again);

        private static bool SameKey(ContentKey? held, ContentKey? again) =>
            held is null ? again is null : again is not null && held.Epoch == again.Epoch && held.Wrapped.Span.SequenceEqual(again.Wrapped.Span);
    }
}
