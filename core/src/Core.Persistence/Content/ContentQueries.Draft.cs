namespace Core.Persistence.Content;

/// <summary>The statements of the drafts of the annotation: identifiers of the taxonomy and of the target, never a word of the material.</summary>
public static partial class ContentQueries
{
    /// <summary>Keeps the draft of the person declared on an item they have, in the place of the one before, and counts its term again; no row when the item is not theirs.</summary>
    internal const string InsertDraft =
        "INSERT INTO content.annotation_draft (domain_id, person_id, item_id, undecided, undecided_reason, categories, principal, principal_tied, axis_values) "
        + "SELECT a.domain_id, a.person_id, a.item_id, @undecided, @reason, @categories, @principal, @tied, @axes "
        + "FROM content.assignment a WHERE a.person_id = @person AND a.item_id = @item AND " + InForce
        + "ON CONFLICT ON CONSTRAINT annotation_draft_one_for_each DO UPDATE SET undecided = excluded.undecided, undecided_reason = excluded.undecided_reason, "
        + "categories = excluded.categories, principal = excluded.principal, principal_tied = excluded.principal_tied, axis_values = excluded.axis_values, "
        + "saved_at = pg_catalog.now() RETURNING id";

    /// <summary>The draft of the person on the item, within its term and kept since the item was last given to them; no row otherwise.</summary>
    internal const string ReadDraft =
        "SELECT d.undecided, d.undecided_reason, d.categories, d.principal, d.principal_tied, d.axis_values, d.saved_at FROM content.annotation_draft d "
        + "JOIN content.assignment a ON a.person_id = d.person_id AND a.item_id = d.item_id AND a.made_at <= d.saved_at AND " + InForce
        + "WHERE d.person_id = @person AND d.item_id = @item AND d.saved_at > pg_catalog.now() - @lifetime";

    /// <summary>Removes the drafts of the domain declared that are past their term.</summary>
    internal const string RemoveExpiredDrafts = "DELETE FROM content.annotation_draft WHERE saved_at <= pg_catalog.now() - @lifetime";
}
