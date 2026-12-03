namespace Core.Persistence.Content;

/// <summary>The statements of the review of the sample that the database itself guards against an item without the pseudonymized text.</summary>
public static partial class ContentQueries
{
    /// <summary>
    /// Records the clean review of the approval, for an open batch whose sample was drawn and not reviewed, only if every item of the sample has the pseudonymized text and none is withheld,
    /// so that an item that loses it after the check writes nothing.
    /// </summary>
    internal const string CloseBatchApproval =
        "UPDATE content.ingestion_batch SET reviewed_by = @reviewer WHERE id = @id AND state = 'open' AND review_sample IS NOT NULL AND reviewed_by IS NULL "
        + "AND public.batch_sample_pseudonymized(id, domain_id, cardinality(string_to_array(review_sample, ','))) "
        + "AND NOT public.batch_sample_withheld(id, domain_id, cardinality(string_to_array(review_sample, ',')))";

    /// <summary>
    /// Records the review that stopped at an item without the pseudonymized text and rejects the batch with it, in the one statement, only at the first item of the sample without the
    /// text and at a place the review reached (issue 946), and never at a withheld item.
    /// </summary>
    internal const string CloseBatchReviewAbsent =
        "UPDATE content.ingestion_batch SET reviewed_by = @reviewer, review_finding = @finding, finding_position = @place, state = 'rejected', motive = @motive "
        + "WHERE id = @id AND state = 'open' AND review_sample IS NOT NULL AND reviewed_by IS NULL "
        + "AND @place BETWEEN 1 AND least(reviewed_position + 1, cardinality(string_to_array(review_sample, ','))) "
        + "AND NOT public.batch_sample_pseudonymized(id, domain_id, @place) AND public.batch_sample_pseudonymized(id, domain_id, @place - 1) "
        + "AND NOT public.batch_sample_item_withheld(id, domain_id, @place)";

    /// <summary>
    /// Records the review that stopped at a withheld item and rejects the batch with it, in the one statement, only at the first withheld item of the sample and at a place the review
    /// reached.
    /// </summary>
    internal const string CloseBatchReviewWithheld =
        "UPDATE content.ingestion_batch SET reviewed_by = @reviewer, review_finding = @finding, finding_position = @place, state = 'rejected', motive = @motive "
        + "WHERE id = @id AND state = 'open' AND review_sample IS NOT NULL AND reviewed_by IS NULL "
        + "AND @place BETWEEN 1 AND least(reviewed_position + 1, cardinality(string_to_array(review_sample, ','))) "
        + "AND public.batch_sample_item_withheld(id, domain_id, @place) AND NOT public.batch_sample_withheld(id, domain_id, @place - 1)";
}
