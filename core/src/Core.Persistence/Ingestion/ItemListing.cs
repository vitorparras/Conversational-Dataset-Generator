using System.Data;
using Core.Persistence.Content;
using Core.Persistence.Custody.Chain;
using Core.Persistence.People;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Ingestion;

/// <summary>The list of the stock of one domain: the items of its accepted batches, read in the transaction of that domain, so the row policy hides every other.</summary>
public sealed class ItemListing
{
    private const int MostTaken = 101;
    private const int MostSkipped = 1_000_000;
    private readonly NpgsqlDataSource dataSource;

    /// <summary>The list is read through the data source built with the application's credential.</summary>
    public ItemListing(NpgsqlDataSource dataSource)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        this.dataSource = dataSource;
    }

    /// <summary>A page of the items of the domain, the newest first.</summary>
    /// <param name="actor">Who reads the list.</param>
    /// <param name="domainId">The domain of work.</param>
    /// <param name="filter">The batch, the condition, the form, the origin, who submitted and the page.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public Task<IReadOnlyList<CollectionEntry>> PageAsync(ContentActor actor, int domainId, CollectionFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(domainId);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentOutOfRangeException.ThrowIfNegative(filter.Skip);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(filter.Skip, MostSkipped);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(filter.Take);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(filter.Take, MostTaken);
        if (filter.Annotation is not null)
        {
            throw new ArgumentException("A reader may not reach the annotations of others, so only the counted page filters by how far they are.", nameof(filter));
        }

        return ReadingAsync(actor, domainId, filter, cancellationToken);
    }

    /// <summary>
    /// The totals of the filter and the page asked of it, both read by one statement over the stock as it was when the reader was judged: an item that comes in or leaves meanwhile
    /// is in both or in neither. A page past the last is the last. Each item of the page comes with how far its annotation is: the curation that reads the list does not reach the
    /// annotations, so once the reader is known to hold the curation of the domain the reading goes on as the work of the system that counts them, and takes out only how far each item is.
    /// Who holds another function in the domain, or none, reads an empty page.
    /// </summary>
    /// <param name="actor">Who reads the list.</param>
    /// <param name="domainId">The domain of work.</param>
    /// <param name="filter">The batch, the condition, the form, how far the annotation is and the size of the page; its skip is not looked at.</param>
    /// <param name="asked">The page asked, from one.</param>
    /// <param name="pagesOf">How many pages a number of items takes on the screen, at least one.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public Task<CollectionPage> CountedPageAsync(ContentActor actor, int domainId, CollectionFilter filter, int asked, Func<long, int> pagesOf, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(domainId);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(filter.Take);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(filter.Take, MostTaken);
        ArgumentNullException.ThrowIfNull(pagesOf);
        return CountedReadingAsync(actor, domainId, filter, asked, pagesOf, cancellationToken);
    }

    /// <summary>Who submitted the accepted batches of the domain, by identifier, each once, as the filter offers them; nobody, for who does not hold the curation of the domain.</summary>
    /// <param name="actor">Who reads the list.</param>
    /// <param name="domainId">The domain of work.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public Task<IReadOnlyList<long>> SubmittersAsync(ContentActor actor, int domainId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(domainId);
        return SubmittersReadingAsync(actor, domainId, cancellationToken);
    }

    private async Task<IReadOnlyList<long>> SubmittersReadingAsync(ContentActor actor, int domainId, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, actor, domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var scope = transaction.AsCustodyScope();
            return await IsCuratedAsync(scope, cancellationToken).ConfigureAwait(false)
                ? await RowsAsync(scope, ContentQueries.ReadCollectionSubmitters, [], row => row.GetInt64(0), cancellationToken).ConfigureAwait(false)
                : [];
        }
    }

    /// <summary>Whether who the transaction declared is the system or holds the curation of the domain it declared.</summary>
    private static async Task<bool> IsCuratedAsync(CustodyScope scope, CancellationToken cancellationToken)
    {
        Bound[] curation = [new("curation", NpgsqlDbType.Text, PersonFunctions.Curation)];
        return await ScalarAsync(scope, (ContentQueries.ReadCuratedDomain, curation), cancellationToken).ConfigureAwait(false) is not null;
    }

    private static Bound[] ValuesOf(CollectionFilter filter) =>
    [
        new("item", NpgsqlDbType.Bigint, filter.Item),
        new("batch", NpgsqlDbType.Bigint, filter.Batch),
        new("condition", NpgsqlDbType.Text, filter.Condition is { } condition ? CodeOf(condition) : null),
        new("form", NpgsqlDbType.Text, filter.Form),
        new("origin", NpgsqlDbType.Text, filter.Origin),
        new("submitter", NpgsqlDbType.Bigint, filter.SubmittedBy),
        new("standing", NpgsqlDbType.Text, filter.Annotation is { } annotation ? CodeOf(annotation) : null),
        new("annotation", NpgsqlDbType.Text, PersonFunctions.Annotation),
        new("take", NpgsqlDbType.Integer, filter.Take),
        new("skip", NpgsqlDbType.Integer, filter.Skip),
    ];

    private static string CodeOf(CollectionCondition condition) => condition switch
    {
        CollectionCondition.Emptied => "emptied",
        CollectionCondition.Reversal => "reversal",
        _ => "held",
    };

    private static string CodeOf(CollectionAnnotation annotation) => annotation switch
    {
        CollectionAnnotation.Closed => "closed",
        CollectionAnnotation.Waiting => "waiting",
        CollectionAnnotation.InDivergence => "divergence",
        CollectionAnnotation.Resolved => "resolved",
        CollectionAnnotation.Undecidable => "undecidable",
        _ => "none",
    };

    internal static CollectionCondition ConditionOf(string code) => code switch
    {
        "emptied" => CollectionCondition.Emptied,
        "reversal" => CollectionCondition.Reversal,
        _ => CollectionCondition.Held,
    };

    private static CollectionAnnotation AnnotationOf(string code) => code switch
    {
        "closed" => CollectionAnnotation.Closed,
        "waiting" => CollectionAnnotation.Waiting,
        "divergence" => CollectionAnnotation.InDivergence,
        "resolved" => CollectionAnnotation.Resolved,
        "undecidable" => CollectionAnnotation.Undecidable,
        _ => CollectionAnnotation.None,
    };

    private async Task<CollectionPage> CountedReadingAsync(ContentActor actor, int domainId, CollectionFilter filter, int asked, Func<long, int> pagesOf, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, actor, domainId, IsolationLevel.RepeatableRead, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var scope = transaction.AsCustodyScope();
            if (!await IsCuratedAsync(scope, cancellationToken).ConfigureAwait(false))
            {
                return new(new(0, 0), 1, []);
            }

            await ContentTransaction.DeclareInScopeAsync(scope, ContentActor.Of(SystemWork.Assignment), domainId, cancellationToken).ConfigureAwait(false);
            var skip = Math.Min((long)(Math.Clamp(asked, 1, pagesOf(MostSkipped)) - 1) * filter.Take, MostSkipped);
            var read = await RowsAsync(scope, ContentQueries.ReadCountedCollection, ValuesOf(filter with { Skip = (int)skip }), CountedOf, cancellationToken).ConfigureAwait(false);
            var totals = read is [var first, ..] ? first.Totals : new CollectionTotals(0, 0);
            return new(totals, Math.Clamp(asked, 1, pagesOf(totals.Items)), [.. read.Select(row => row.Entry)]);
        }
    }

    private static (CollectionEntry Entry, CollectionTotals Totals) CountedOf(NpgsqlDataReader row) =>
        (EntryOf(row) with { Annotation = AnnotationOf(row.GetString(5)) }, new(row.GetInt64(6), row.GetInt64(7)));

    private static CollectionEntry EntryOf(NpgsqlDataReader row) =>
        new(row.GetInt64(0), row.GetInt64(1), row.GetFieldValue<DateTimeOffset>(2), row.IsDBNull(3) ? null : row.GetString(3), ConditionOf(row.GetString(4)));

    private async Task<IReadOnlyList<CollectionEntry>> ReadingAsync(ContentActor actor, int domainId, CollectionFilter filter, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, actor, domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            return await RowsAsync(transaction.AsCustodyScope(), ContentQueries.ReadCollection, ValuesOf(filter), EntryOf, cancellationToken).ConfigureAwait(false);
        }
    }
}
