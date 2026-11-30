namespace Core.Persistence.Content;

/// <summary>The statements of the review of the sample that the database itself guards against an item without the pseudonymized text.</summary>
public static partial class ContentQueries
{
    /// <summary>
    /// Records the clean review of the approval, for an open batch whose sample was drawn and not reviewed, only if every item of the sample has the pseudonymized text, so that an item that
    /// loses it after the check writes nothing.
    /// </summary>
    internal const string CloseBatchApproval =
        "UPDATE content.ingestion_batch SET reviewed_by = @reviewer WHERE id = @id AND state = 'open' AND review_sample IS NOT NULL AND reviewed_by IS NULL "
        + "AND public.batch_sample_pseudonymized(id, domain_id, cardinality(string_to_array(review_sample, ',')))";
}
