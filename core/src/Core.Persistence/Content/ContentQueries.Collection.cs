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
        + "CASE WHEN EXISTS (SELECT 1 FROM content.item_emptied e WHERE e.item_id = l.item_id) THEN 'emptied' "
        + "WHEN EXISTS (SELECT 1 FROM (" + ReadReversalStanding + ") q WHERE q.item_id = l.item_id AND q.state IN ('pending', 'expired')) THEN 'reversal' "
        + "ELSE 'held' END AS condition "
        + "FROM content.item_listing l JOIN content.ingestion_batch b ON b.id = l.batch_id AND b.domain_id = l.domain_id WHERE b.state = 'accepted' AND (@item::bigint IS NULL OR l.item_id = @item)) c "
        + "WHERE (@batch::bigint IS NULL OR c.batch_id = @batch) AND (@condition::text IS NULL OR c.condition = @condition) "
        + "ORDER BY c.recorded_at DESC, c.item_id DESC LIMIT @take OFFSET @skip";
}
