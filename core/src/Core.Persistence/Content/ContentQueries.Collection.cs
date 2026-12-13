namespace Core.Persistence.Content;

/// <summary>The statements of the list of the stock (issue 611): what each item of an accepted batch is, never a word of it and never a read of the table of the texts.</summary>
public static partial class ContentQueries
{
    /// <summary>
    /// Every item of accepted batches of the domain declared, with its batch, entrance, form and condition: emptied, with a request of reversal waiting for a decision
    /// (pending or expired, as <see cref="ReadReversalRequests"/> counts it), or held; only those of one batch when it is given.
    /// </summary>
    internal const string ReadAcceptedItems =
        "SELECT l.item_id, l.batch_id, l.recorded_at, COALESCE(l.accommodated_into, b.declared_form) AS form, "
        + "CASE WHEN EXISTS (SELECT 1 FROM content.item_emptied e WHERE e.item_id = l.item_id) THEN 'emptied' "
        + "WHEN EXISTS (SELECT 1 FROM (" + ReadReversalStanding + ") q WHERE q.item_id = l.item_id AND q.state IN ('pending', 'expired')) THEN 'reversal' "
        + "ELSE 'held' END AS condition "
        + "FROM content.item_listing l JOIN content.ingestion_batch b ON b.id = l.batch_id AND b.domain_id = l.domain_id "
        + "WHERE b.state = 'accepted' AND (@batch::bigint IS NULL OR l.batch_id = @batch)";

    /// <summary>A page of <see cref="ReadAcceptedItems"/>, the newest first, filtered by item, by condition and by form when any is given.</summary>
    internal const string ReadCollection =
        "SELECT c.item_id, c.batch_id, c.recorded_at, c.form, c.condition FROM (" + ReadAcceptedItems + ") c WHERE " + CollectionFiltered
        + " ORDER BY c.recorded_at DESC, c.item_id DESC LIMIT @take OFFSET @skip";

    /// <summary>How many items and how many batches <see cref="ReadCollection"/> lists over all its pages; no row when it lists none, as no other query answers a row of nothing.</summary>
    internal const string ReadCollectionTotals =
        "SELECT count(*), count(DISTINCT c.batch_id) FROM (" + ReadAcceptedItems + ") c WHERE " + CollectionFiltered + " HAVING count(*) > 0";

    private const string CollectionFiltered =
        "(@item::bigint IS NULL OR c.item_id = @item) AND (@condition::text IS NULL OR c.condition = @condition) AND (@form::text IS NULL OR c.form = @form)";

    /// <summary>How many of <see cref="ReadAcceptedItems"/> of each batch hold each condition, as the list of the stock names it.</summary>
    internal const string ReadConditionCounts = "SELECT c.batch_id, c.condition, count(*) FROM (" + ReadAcceptedItems + ") c GROUP BY 1, 2";

    /// <summary>How many batches of the domain declared hold each state; only the batch given, when one is, and no row when the domain has no such batch.</summary>
    internal const string ReadBatchStateCounts = "SELECT state, count(*) FROM content.ingestion_batch WHERE (@batch::bigint IS NULL OR id = @batch) GROUP BY state";
}
