using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Rerun;
using Core.Persistence.Content.Sealing;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Chain.Append;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Writing;

/// <summary>
/// The replacement of spans of the pseudonymized text of an item, in the transaction of who decided it: the text is opened with the event of the system, each span, with the whole
/// address it touches, gives its place to a marker no batch holds, and the text is sealed again under the key of the item and cleared. The raw and the sanitized texts and the map stay as
/// they are.
/// </summary>
public sealed class PseudonymizedReplacement
{
    private const NpgsqlDbType TextArray = (NpgsqlDbType)((int)NpgsqlDbType.Array + (int)NpgsqlDbType.Text);

    private readonly NpgsqlDataSource dataSource;
    private readonly ProtectedContent content;
    private readonly Func<string, IReadOnlyList<string>> codePoints;
    private readonly Func<IReadOnlyList<string>, Range, Range> whole;

    /// <summary>The replacement over the content of one opening of the keys.</summary>
    /// <param name="dataSource">The source of the connections, with the application's credential.</param>
    /// <param name="content">Opens and seals the text with the key of the item.</param>
    /// <param name="codePoints">The code points of a text, in which the limits of a span are counted.</param>
    /// <param name="whole">The span that leaves, of the code points of a text and a span of it: the span itself, or a longer one that holds it, as the whole address it touches.</param>
    public PseudonymizedReplacement(
        NpgsqlDataSource dataSource, ProtectedContent content, Func<string, IReadOnlyList<string>> codePoints, Func<IReadOnlyList<string>, Range, Range> whole)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(codePoints);
        ArgumentNullException.ThrowIfNull(whole);
        this.dataSource = dataSource;
        this.content = content;
        this.codePoints = codePoints;
        this.whole = whole;
    }

    /// <summary>The text of the item, sealed and held until the transaction ends; none when the item was emptied or holds none.</summary>
    internal static async Task<HeldText?> HoldAsync(CustodyScope scope, (int DomainId, long ItemId) item, CancellationToken cancellationToken) =>
        (await RowsAsync(
            scope,
            ContentQueries.ReadTextToReplace,
            [new("item", NpgsqlDbType.Bigint, item.ItemId)],
            row => row.IsDBNull(0)
                ? null
                : new HeldText(item.DomainId, item.ItemId, row.GetFieldValue<byte[]>(0), new ContentKey(row.GetInt32(1), row.GetFieldValue<byte[]>(2)), row.GetString(3), row.GetInt64(4)),
            cancellationToken).ConfigureAwait(false)).SingleOrDefault();

    /// <summary>Replaces the spans; none when the text does not open, and otherwise what the chain answered.</summary>
    internal async Task<CustodyResult?> ReplaceAsync(CustodyScope scope, HeldText held, IEnumerable<SpanReplacement> spans, CancellationToken cancellationToken)
    {
        if (await SealedValueRefusal.OfAsync(dataSource, content, held.Sealed, held.Key, cancellationToken).ConfigureAwait(false) is not null)
        {
            return null;
        }

        var reading = CustodyEvent.Of(CustodyAuthor.System, new CustodyItem(CustodyItemKind.ItemText, held.ItemId), CustodyStep.PseudonymizedTextRead, CustodyReason.ContentRead);
        var read = await CustodyAppend.AppendAsync(scope, reading, cancellationToken).ConfigureAwait(false);
        if (read.Outcome != CustodyOutcome.Appended)
        {
            return read;
        }

        var points = codePoints(content.Open(ContentColumns.PseudonymizedText, held.DomainId, held.Sealed, held.Key)).ToList();
        foreach (var span in Outermost(spans, points).AsEnumerable().Reverse())
        {
            points.RemoveRange(span.Start, span.End - span.Start);
            points.Insert(span.Start, await WonAsync(scope, held, span.DrawMarker, cancellationToken).ConfigureAwait(false));
        }

        return await WriteAsync(scope, held, string.Concat(points), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The spans in order, stretched and without the ones inside another: what holds them gives its place whole, to the marker of the one that starts first.</summary>
    private List<SpanReplacement> Outermost(IEnumerable<SpanReplacement> spans, List<string> points)
    {
        var outermost = new List<SpanReplacement>();
        foreach (var span in spans.OrderBy(span => span.Start).ThenByDescending(span => span.End))
        {
            var stretched = whole(points, span.Start..span.End);
            var (start, end) = (stretched.Start.Value, stretched.End.Value);
            if (outermost is [.., var last] && start < last.End)
            {
                outermost[^1] = last with { End = Math.Max(last.End, end) };
                continue;
            }

            outermost.Add(span with { Start = start, End = end });
        }

        return outermost;
    }

    /// <summary>The first marker drawn that no batch held, held from now on for the batch of the item.</summary>
    private static async Task<string> WonAsync(CustodyScope scope, HeldText held, Func<string> draw, CancellationToken cancellationToken)
    {
        for (var drawn = 0; drawn < RerunMarkers.Draws; drawn++)
        {
            Bound[] values =
            [
                new("domain", NpgsqlDbType.Integer, held.DomainId), new("batch", NpgsqlDbType.Bigint, held.BatchId), new("markers", TextArray, new[] { draw() }),
            ];
            if (await ScalarAsync(scope, (ContentQueries.InsertMarkersWon, values), cancellationToken).ConfigureAwait(false) is string won)
            {
                return won;
            }
        }

        throw new InvalidOperationException("Every draw of the replacement met a marker a batch holds.");
    }

    private async Task<CustodyResult> WriteAsync(CustodyScope scope, HeldText held, string text, CancellationToken cancellationToken)
    {
        Bound[] written =
        [
            new("item", NpgsqlDbType.Bigint, held.ItemId),
            new("pseudonymized", NpgsqlDbType.Bytea, content.Reseal(ContentColumns.PseudonymizedText, held.DomainId, held.Key, text).Envelope.ToArray()),
        ];
        _ = await ScalarAsync(scope, (ContentQueries.CloseReportedSpans, written), cancellationToken).ConfigureAwait(false);
        Bound[] cleared = [new("domain", NpgsqlDbType.Integer, held.DomainId), new("item", NpgsqlDbType.Bigint, held.ItemId), new("version", NpgsqlDbType.Text, held.Version)];
        _ = await ScalarAsync(scope, (ContentQueries.InsertItemClearance, cleared), cancellationToken).ConfigureAwait(false);
        return await CustodyAppend.AppendAsync(scope, CustodyEvent.ItemCleared(held.ItemId), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The pseudonymized text of an item as it is stored, with its key, the version it is cleared for and its batch.</summary>
    internal sealed record HeldText(int DomainId, long ItemId, byte[] Sealed, ContentKey Key, string Version, long BatchId);
}
