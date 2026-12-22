namespace Core.Persistence.Content;

/// <summary>The statements of the drafts of the annotation: identifiers of the taxonomy and of the target, never a word of the material.</summary>
public static partial class ContentQueries
{
    /// <summary>The draft <c>d</c> is within its term and was kept since the assignment <c>a</c> was made.</summary>
    private const string DraftStands = "a.made_at <= d.saved_at AND d.saved_at > pg_catalog.now() - @lifetime::interval";

    /// <summary>The last annotation the person recorded of the target of a draft: of the item, or of the whole material of it, whichever the draft is of; none when there is none.</summary>
    internal const string ReadLastRecorded =
        "SELECT n.id FROM content.annotation n WHERE n.author_id = @person AND ((NOT @whole AND n.item_id = @item AND n.target_kind = 'item') "
        + "OR (@whole AND n.batch_id = (SELECT l.batch_id FROM content.item_listing l WHERE l.item_id = @item))) ORDER BY n.id DESC LIMIT 1";

    /// <summary>
    /// Keeps the draft of the person declared on an item, in the place of the one before of the same level, and counts its term again. What stood stays begun when it was, and what no longer did begins now; no row when the person recorded the target since the draft was sent, or
    /// when the item is emptied.
    /// </summary>
    internal const string InsertDraft =
        "INSERT INTO content.annotation_draft AS d (domain_id, person_id, item_id, undecided, undecided_reason, categories, principal, principal_tied, axis_values, whole, support) "
        + "SELECT @domain, @person, @item, @undecided, @reason, @categories, @principal, @tied, @axes, @whole, @support "
        + "WHERE (" + ReadLastRecorded + ") IS NOT DISTINCT FROM @after AND NOT EXISTS (SELECT 1 FROM content.item_emptied e WHERE e.item_id = @item) "
        + "ON CONFLICT ON CONSTRAINT annotation_draft_one_for_each DO UPDATE SET undecided = excluded.undecided, undecided_reason = excluded.undecided_reason, "
        + "categories = excluded.categories, principal = excluded.principal, principal_tied = excluded.principal_tied, axis_values = excluded.axis_values, "
        + "support = excluded.support, saved_at = pg_catalog.now(), begun_at = CASE WHEN EXISTS (SELECT 1 FROM content.assignment a "
        + "WHERE a.person_id = d.person_id AND a.item_id = d.item_id AND a.passage = 1 AND " + InForce + "AND " + OfLastCampaign + "AND " + DraftStands
        + ") THEN d.begun_at ELSE pg_catalog.now() END RETURNING d.item_id";

    /// <summary>The drafts of the person on the item, one for each level at most, the last one kept first, within their term and kept since the item was last given to them; no row otherwise.</summary>
    internal const string ReadDraft =
        "SELECT d.undecided, d.undecided_reason, d.categories, d.principal, d.principal_tied, d.axis_values, d.whole, d.saved_at, d.support FROM content.annotation_draft d "
        + "JOIN content.assignment a ON a.person_id = d.person_id AND a.item_id = d.item_id AND a.passage = 1 AND " + InForce + "AND " + OfLastCampaign
        + "WHERE d.person_id = @person AND d.item_id = @item AND " + DraftStands + " ORDER BY d.saved_at DESC";

    /// <summary>Removes the drafts of the domain declared that are past their term.</summary>
    internal const string RemoveExpiredDrafts = "DELETE FROM content.annotation_draft WHERE saved_at <= pg_catalog.now() - @lifetime::interval";
}
