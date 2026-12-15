namespace Core.Persistence.Content;

/// <summary>The statements of the annotations (issue 122): identifiers of the taxonomy and of the target, never a word of the material.</summary>
public static partial class ContentQueries
{
    /// <summary>
    /// Writes an annotation of an item, of a span of it or of a conversation, with the provenance the core derived, under the domain declared: decided when no reason for not deciding
    /// is given; a correction is never independent. A span is written only while the clearance its limits were measured under is the one of the item, which a change of the text
    /// takes away; otherwise no row.
    /// </summary>
    internal const string InsertAnnotation =
        "INSERT INTO content.annotation (domain_id, author_id, taxonomy_version, target_kind, item_id, batch_id, span_start, span_end, span_unit, outcome, undecided_reason, "
        + "categories, principal, principal_derived, axis_values, provenance, suggestion_version, corrects, not_independent) "
        + "SELECT @domain, @author, @version, CASE WHEN @batch::bigint IS NOT NULL THEN 'batch' WHEN @start::integer IS NOT NULL THEN 'span' ELSE 'item' END, @item, @batch, @start, "
        + "@end, @unit, CASE WHEN @reason::text IS NULL THEN 'decided' ELSE 'undecided' END, @reason, @categories, @principal, @derived, "
        + "@axes, @provenance, @suggestion, @corrects, @corrects::bigint IS NOT NULL "
        + "WHERE @clearance::bigint IS NULL OR EXISTS (SELECT 1 FROM content.item_cleared c WHERE c.id = @clearance AND c.item_id = @item) RETURNING id";

    /// <summary>The clearance of the item, written again at each change of its text; no row when nothing of it can be read.</summary>
    internal const string ReadItemClearance = "SELECT id FROM content.item_cleared WHERE item_id = @id";

    /// <summary>Whether the batch is a conversation of the domain declared, accepted, which is what is annotated as a whole above its messages.</summary>
    internal const string ReadConversationReached =
        "SELECT EXISTS (SELECT 1 FROM content.ingestion_batch WHERE id = @id AND state = 'accepted' AND declared_form = 'conversation')";

    /// <summary>The item, the limits of the span and whether it is stale, of an annotation of a span the actor reaches.</summary>
    internal const string ReadAnnotatedSpan = "SELECT a.item_id, a.span_start, a.span_end, EXISTS (SELECT 1 FROM content.annotation_stale s WHERE s.annotation_id = a.id) "
        + "FROM content.annotation a WHERE a.id = @id AND a.target_kind = 'span'";

    /// <summary>Every row of the annotations of the domain declared, for the copy of the data, each correction after what it corrects.</summary>
    internal const string ReadCopyAnnotation = "SELECT pg_catalog.to_jsonb(t)::text FROM content.annotation t ORDER BY id";

    /// <summary>Every mark of a stale annotation of the domain declared, for the copy of the data.</summary>
    internal const string ReadCopyAnnotationStale = "SELECT pg_catalog.to_jsonb(t)::text FROM content.annotation_stale t ORDER BY id";
}
