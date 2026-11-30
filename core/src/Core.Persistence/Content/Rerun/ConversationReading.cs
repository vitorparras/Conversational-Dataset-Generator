using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Sealing;
using Core.Persistence.Content.Writing;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Npgsql;

namespace Core.Persistence.Content.Rerun;

/// <summary>
/// What the rerun of an item opens of its batch (issue 958): each map, raw text and list of occurrences of an item of the batch, opened by the protected content reader only after the
/// system's reading is recorded in the chain, in a transaction of its own, so that the event stays when the rerun is undone. A reading the chain does not record, or of an item emptied
/// since, opens nothing.
/// </summary>
public sealed class ConversationReading
{
    private readonly ProtectedContentReader reader;
    private readonly int domainId;

    internal ConversationReading(NpgsqlDataSource dataSource, ProtectedContent protectedContent, int domainId)
    {
        reader = new ProtectedContentReader(dataSource, protectedContent, new CustodyChain(dataSource));
        this.domainId = domainId;
    }

    /// <summary>The entries of the map, opened with the event of its reading; none when it was not read.</summary>
    /// <param name="mapId">The map.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<IReadOnlyList<NewMapEntry>?> MapAsync(long mapId, CancellationToken cancellationToken) =>
        (await OpenedAsync(ContentColumns.Entries, mapId, cancellationToken).ConfigureAwait(false)).Text is { } entries ? MapEntryJson.Read(entries) : null;

    /// <summary>The raw text of the item, opened with the event of its reading; none when it was not read.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<string?> RawAsync(long itemId, CancellationToken cancellationToken) =>
        (await OpenedAsync(ContentColumns.RawText, itemId, cancellationToken).ConfigureAwait(false)).Text;

    /// <summary>The occurrences of the item and their destinations, opened with the event of their reading; none when they were not read or never decided.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<IReadOnlyList<ItemOccurrence>?> OccurrencesAsync(long itemId, CancellationToken cancellationToken) =>
        (await OpenedAsync(ContentColumns.Occurrences, itemId, cancellationToken).ConfigureAwait(false)).Text is { } occurrences ? OccurrenceJson.Read(occurrences) : null;

    /// <summary>The column of the row, read by the system with its event recorded first.</summary>
    internal Task<ContentReadResult> OpenedAsync(ProtectedColumn column, long rowId, CancellationToken cancellationToken) =>
        reader.ReadAsync(new ContentRead(CustodyAuthor.System, column, domainId, rowId), cancellationToken);
}
