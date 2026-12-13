namespace Core.Persistence.Content;

/// <summary>The statements of the list of the stock (issue 611): what each item of an accepted batch is, never a word of it and never a read of the table of the texts.</summary>
public static partial class ContentQueries
{
    /// <summary>
    /// A page of the items of accepted batches of the domain declared, the newest first, each with its batch, entrance, form and condition: emptied, with a request of reversal
    /// waiting for a decision (pending or expired, as <see cref="ReadReversalRequests"/> counts it), or held; filtered by batch and by condition when either is given.
    /// </summary>
    internal const string ReadCollection =
        "SELECT c.item_id, c.batch_id, c.recorded_at, c.form, c.condition FROM (SELECT l.item_id, l.batch_id, l.recorded_at, COALESCE(l.accommodated_into, b.declared_form) AS form, "
        + ConditionOfItem + " AS condition " + AcceptedItems + " AND (@item::bigint IS NULL OR l.item_id = @item)) c "
        + "WHERE (@batch::bigint IS NULL OR c.batch_id = @batch) AND (@condition::text IS NULL OR c.condition = @condition) "
        + "ORDER BY c.recorded_at DESC, c.item_id DESC LIMIT @take OFFSET @skip";

    /// <summary>How many items of accepted batches of the domain declared hold each condition, as the list of the stock names it; of one batch when it is given.</summary>
    internal const string ReadConditionCounts =
        "SELECT " + ConditionOfItem + " AS condition, count(*) " + AcceptedItems + " AND (@batch::bigint IS NULL OR l.batch_id = @batch) GROUP BY 1";

    /// <summary>How many batches of the domain declared hold each state; only the batch given, when one is, and no row when the domain has no such batch.</summary>
    internal const string ReadBatchStateCounts = "SELECT state, count(*) FROM content.ingestion_batch WHERE (@batch::bigint IS NULL OR id = @batch) GROUP BY state";

    private const string ConditionOfItem =
        "CASE WHEN EXISTS (SELECT 1 FROM content.item_emptied e WHERE e.item_id = l.item_id) THEN 'emptied' "
        + "WHEN EXISTS (SELECT 1 FROM (" + ReadReversalStanding + ") q WHERE q.item_id = l.item_id AND q.state IN ('pending', 'expired')) THEN 'reversal' "
        + "ELSE 'held' END";

    private const string AcceptedItems =
        "FROM content.item_listing l JOIN content.ingestion_batch b ON b.id = l.batch_id AND b.domain_id = l.domain_id WHERE b.state = 'accepted'";
}
