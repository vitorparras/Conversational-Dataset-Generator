using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Chain.Append;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Arbitrating;

/// <summary>Opens the divergence of an item in the transaction that writes its second independent reading, when the two differ in what the campaign declared that counts.</summary>
internal static class DivergenceOpening
{
    /// <summary>Compares the reading just written with the one before it and opens the divergence, if there is one; what the chain refused, or null.</summary>
    /// <param name="scope">The transaction that wrote the reading, declared in the name of its author, as it is left when nothing is refused.</param>
    /// <param name="comparison">What says where two readings differ.</param>
    /// <param name="row">The annotation written; one that corrects, or that is not of a whole item, opens nothing.</param>
    /// <param name="written">Its identifier.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    internal static async Task<CustodyResult?> OpenAsync(CustodyScope scope, DivergenceComparison comparison, AnnotationRow row, long written, CancellationToken cancellationToken)
    {
        if (row is not { Corrects: null, Span: null, ItemId: { } item, Campaign: { } campaign })
        {
            return null;
        }

        // The system compares, since the annotation of another is hidden from the author, and the author goes on.
        await ContentTransaction.DeclareInScopeAsync(scope, ContentActor.Of(SystemWork.Assignment), row.DomainId, cancellationToken).ConfigureAwait(false);
        if (await OpenAsync(scope, comparison, (row.DomainId, campaign, item, written), cancellationToken).ConfigureAwait(false) is { } refused)
        {
            // The server aborted the transaction, and any statement after this would fail in the place of the refusal.
            return refused;
        }

        await ContentTransaction.DeclareInScopeAsync(scope, ContentActor.Person(row.AuthorId), row.DomainId, cancellationToken).ConfigureAwait(false);
        return null;
    }

    /// <summary>The independent readings of the item in the campaign, in the order they were written, without what corrected them later.</summary>
    internal static Task<List<AnnotationReading>> ReadingsAsync(CustodyScope scope, long campaign, long item, CancellationToken cancellationToken) =>
        RowsAsync(scope, ContentQueries.ReadIndependentReadings, [Identifier("campaign", campaign), Identifier("item", item)], ReadingOf, cancellationToken);

    private static async Task<CustodyResult?> OpenAsync(
        CustodyScope scope, DivergenceComparison comparison, (int Domain, long Campaign, long Item, long Written) at, CancellationToken cancellationToken)
    {
        var readings = await ReadingsAsync(scope, at.Campaign, at.Item, cancellationToken).ConfigureAwait(false);
        if (readings is not [var first, var second] || second.Id != at.Written)
        {
            return null;
        }

        var counts = await RowsAsync(
            scope, ContentQueries.ReadCountedInDivergence, [Identifier("campaign", at.Campaign)], row => (row.GetBoolean(0), row.GetBoolean(1), row.GetBoolean(2)), cancellationToken)
            .ConfigureAwait(false);
        var (categories, principal, axes) = counts.Single();
        var differs = comparison(first, second, categories, principal, axes);
        if (differs.Count == 0)
        {
            return null;
        }

        Bound[] values =
        [
            new("domain", NpgsqlDbType.Integer, at.Domain), Identifier("campaign", at.Campaign), Identifier("item", at.Item), Identifier("first", first.Id), Identifier("second", second.Id),
            new("differs", NpgsqlDbType.Text, string.Join('\n', differs)),
        ];
        var divergence = (long)(await ScalarAsync(scope, (ContentQueries.InsertDivergence, values), cancellationToken).ConfigureAwait(false))!;
        return await CustodyAppend.AppendAsync(scope, CustodyEvent.DivergenceOpened(divergence), cancellationToken).ConfigureAwait(false) is { Outcome: not CustodyOutcome.Appended } refused
            ? refused
            : null;
    }

    private static AnnotationReading ReadingOf(NpgsqlDataReader row) => new(
        row.GetInt64(0),
        row.GetInt64(1),
        row.IsDBNull(2) ? [] : row.GetString(2).Split('\n'),
        row.IsDBNull(3) ? null : row.GetString(3),
        !row.IsDBNull(4) && row.GetBoolean(4),
        (row.IsDBNull(5) ? [] : row.GetString(5).Split('\n')).Select(line => line.Split('/')).ToDictionary(pair => pair[0], pair => pair[1], StringComparer.Ordinal));

    private static Bound Identifier(string name, long value) => new(name, NpgsqlDbType.Bigint, value);
}
