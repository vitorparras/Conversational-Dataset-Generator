namespace Core.Persistence.Content;

/// <summary>The statements of the drafts of the annotation: identifiers of the taxonomy and of the target, never a word of the material.</summary>
public static partial class ContentQueries
{
    /// <summary>The draft <c>d</c> is within its term and was kept since the assignment <c>a</c> was made.</summary>
    private const string DraftStands = "a.made_at <= d.saved_at AND d.saved_at > pg_catalog.now() - @lifetime::interval";

    /// <summary>Keeps the draft of the person declared on an item, in the place of the one before, and counts its term again.</summary>
    internal const string InsertDraft =
        "INSERT INTO content.annotation_draft (domain_id, person_id, item_id, undecided, undecided_reason, categories, principal, principal_tied, axis_values, whole, support) "
        + "VALUES (@domain, @person, @item, @undecided, @reason, @categories, @principal, @tied, @axes, @whole, @support) "
        + "ON CONFLICT ON CONSTRAINT annotation_draft_one_for_each DO UPDATE SET undecided = excluded.undecided, undecided_reason = excluded.undecided_reason, "
        + "categories = excluded.categories, principal = excluded.principal, principal_tied = excluded.principal_tied, axis_values = excluded.axis_values, "
        + "whole = excluded.whole, support = excluded.support, saved_at = pg_catalog.now()";

    /// <summary>The draft of the person on the item, within its term and kept since the item was last given to them; no row otherwise.</summary>
    internal const string ReadDraft =
        "SELECT d.undecided, d.undecided_reason, d.categories, d.principal, d.principal_tied, d.axis_values, d.whole, d.saved_at, d.support FROM content.annotation_draft d "
        + "JOIN content.assignment a ON a.person_id = d.person_id AND a.item_id = d.item_id AND " + InForce
        + "WHERE d.person_id = @person AND d.item_id = @item AND " + DraftStands;

    /// <summary>Removes the drafts of the domain declared that are past their term.</summary>
    internal const string RemoveExpiredDrafts = "DELETE FROM content.annotation_draft WHERE saved_at <= pg_catalog.now() - @lifetime::interval";
}
