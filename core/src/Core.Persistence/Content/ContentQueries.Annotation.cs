namespace Core.Persistence.Content;

/// <summary>The statements of the annotations (issue 122): identifiers of the taxonomy and of the target, never a word of the material.</summary>
public static partial class ContentQueries
{
    /// <summary>
    /// Writes an annotation of an item, with the provenance the core derived, under the domain declared: decided when no reason for not deciding is given; a correction is never
    /// independent.
    /// </summary>
    internal const string InsertAnnotation =
        "INSERT INTO content.annotation (domain_id, author_id, taxonomy_version, target_kind, item_id, outcome, undecided_reason, categories, principal, principal_derived, "
        + "axis_values, provenance, suggestion_version, corrects, not_independent) "
        + "VALUES (@domain, @author, @version, 'item', @item, CASE WHEN @reason::text IS NULL THEN 'decided' ELSE 'undecided' END, @reason, @categories, @principal, @derived, "
        + "@axes, @provenance, @suggestion, @corrects, @corrects::bigint IS NOT NULL) RETURNING id";

    /// <summary>Every row of the annotations of the domain declared, for the copy of the data, each correction after what it corrects.</summary>
    internal const string ReadCopyAnnotation = "SELECT pg_catalog.to_jsonb(t)::text FROM content.annotation t ORDER BY id";
}
