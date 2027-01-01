using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Chain.Append;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content;

/// <summary>Writes the reading of an item by its spans, in the transaction that records it.</summary>
internal static class SpanReadings
{
    /// <summary>The reading written, and each of its spans with its event; no identifier when the text changed since it was shown, and what the chain refused when it refused one.</summary>
    /// <param name="scope">The transaction, declared in the name of who read.</param>
    /// <param name="reading">The reading, already judged against the version in force.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    internal static async Task<(long? Id, CustodyResult? Refused)> WrittenAsync(CustodyScope scope, SpanReading reading, CancellationToken cancellationToken)
    {
        var header = reading.Header;
        Bound[] values =
        [
            new("domain", NpgsqlDbType.Integer, header.DomainId), new("author", NpgsqlDbType.Bigint, header.AuthorId), new("item", NpgsqlDbType.Bigint, header.ItemId),
            new("campaign", NpgsqlDbType.Bigint, header.Campaign), new("version", NpgsqlDbType.Text, header.TaxonomyVersion), new("reason", NpgsqlDbType.Text, header.UndecidedReason),
            new("clearance", NpgsqlDbType.Bigint, reading.Clearance),
        ];
        if (await ScalarAsync(scope, (ContentQueries.InsertSpanReading, values), cancellationToken).ConfigureAwait(false) is not long written)
        {
            return (null, null);
        }

        foreach (var span in reading.Spans)
        {
            if (await Annotations.WrittenAsync(scope, span with { Reading = written }, cancellationToken).ConfigureAwait(false) is not { } annotation)
            {
                return (null, null);
            }

            var told = CustodyEvent.AnnotationRecorded(header.AuthorId, annotation);
            if (await CustodyAppend.AppendAsync(scope, told, cancellationToken).ConfigureAwait(false) is { Outcome: not CustodyOutcome.Appended } refused)
            {
                return (written, refused);
            }
        }

        return (written, null);
    }
}
