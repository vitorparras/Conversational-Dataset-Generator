namespace Core.Persistence.Content;

/// <summary>The statements of the annotations (issue 122): identifiers of the taxonomy and of the target, never a word of the material.</summary>
public static partial class ContentQueries
{
    /// <summary>
    /// Writes an annotation of an item, of a span of it or of a material as a whole, with the provenance and the scope the core derived, under the domain declared: decided when no reason for not deciding
    /// is given; a correction is never independent. A span is written only while the clearance its limits were measured under is the one of the item, which a change of the text
    /// takes away; otherwise no row.
    /// </summary>
    internal const string InsertAnnotation =
        "INSERT INTO content.annotation (domain_id, author_id, taxonomy_version, target_kind, item_id, batch_id, span_start, span_end, span_unit, outcome, undecided_reason, "
        + "categories, principal, principal_derived, axis_values, provenance, suggestion_version, corrects, not_independent, scope_first_item, scope_last_item, scope_neighbour_read, "
        + "scope_items_read, support_whole, campaign_id, reading_id) "
        + "SELECT @domain, @author, @version, CASE WHEN @batch::bigint IS NOT NULL THEN 'batch' WHEN @start::integer IS NOT NULL THEN 'span' ELSE 'item' END, @item, @batch, @start, "
        + "@end, @unit, CASE WHEN @reason::text IS NULL THEN 'decided' ELSE 'undecided' END, @reason, @categories, @principal, @derived, "
        + "@axes, @provenance, @suggestion, @corrects, @corrects::bigint IS NOT NULL, @first, @last, @neighbour, @read, @whole, "
        + "@campaign, @reading "
        + "WHERE @clearance::bigint IS NULL OR EXISTS (SELECT 1 FROM content.item_cleared c WHERE c.id = @clearance AND c.item_id = @item) RETURNING id";

    /// <summary>Writes the reading of an item by its spans, only while the clearance of the text read is the one of the item; otherwise no row.</summary>
    internal const string InsertSpanReading =
        "INSERT INTO content.span_reading (domain_id, author_id, item_id, campaign_id, taxonomy_version, undecided_reason) SELECT @domain, @author, @item, @campaign, @version, @reason "
        + "WHERE @clearance::bigint IS NULL OR EXISTS (SELECT 1 FROM content.item_cleared c WHERE c.id = @clearance AND c.item_id = @item) RETURNING id";

    /// <summary>
    /// Writes the spans of the support of an annotation, in the order given and in the transaction that writes it, which read before that the clearance the limits of each were measured under is
    /// the one of its item.
    /// </summary>
    internal const string InsertAnnotationSupport =
        "INSERT INTO content.annotation_support (domain_id, annotation_id, item_id, span_start, span_end, span_unit) "
        + "SELECT @domain, @annotation, s.item_id, s.span_start, s.span_end, @unit FROM ROWS FROM (pg_catalog.unnest(@items::bigint[]), pg_catalog.unnest(@starts::integer[]), "
        + "pg_catalog.unnest(@ends::integer[])) WITH ORDINALITY AS s (item_id, span_start, span_end, place) ORDER BY s.place";

    /// <summary>The clearance of the item, written again at each change of its text; no row when nothing of it can be read.</summary>
    internal const string ReadItemClearance = "SELECT id FROM content.item_cleared WHERE item_id = @id";

    /// <summary>The items, among the ones given, that can be read, each with its clearance.</summary>
    internal const string ReadItemClearances = "SELECT item_id, id FROM content.item_cleared WHERE item_id = ANY (@items::bigint[])";

    /// <summary>The accepted material, when it is annotated as a whole besides item by item: the conversation, and the document in more than one part; no row otherwise.</summary>
    internal const string ReadWholeMaterial =
        "SELECT w.id FROM content.ingestion_batch w WHERE w.id = @id AND w.state = 'accepted' AND (w.declared_form = 'conversation' "
        + "OR (w.declared_form = 'document' AND (SELECT pg_catalog.count(*) FROM content.item_listing p WHERE p.batch_id = w.id) > 1))";

    /// <summary>The batch is an accepted material of the domain declared, annotated as a whole, with at least one item assigned to the person declared; no row otherwise.</summary>
    internal const string ReadConversationReached =
        "SELECT true FROM (" + ReadWholeMaterial + ") b WHERE EXISTS (SELECT 1 FROM content.assignment a "
        + "JOIN content.item_listing l ON l.item_id = a.item_id WHERE l.batch_id = b.id AND a.person_id = public.declared_person() AND " + InForce + "AND " + OfLastCampaign + ")";

    /// <summary>The item, the limits of the span and whether it is stale, of an annotation of a span the actor reaches.</summary>
    internal const string ReadAnnotatedSpan = "SELECT a.item_id, a.span_start, a.span_end, EXISTS (SELECT 1 FROM content.annotation_stale s WHERE s.annotation_id = a.id) "
        + "FROM content.annotation a WHERE a.id = @id AND a.target_kind = 'span'";

    /// <summary>The item, the limits and whether it is stale, of a span of the support of an annotation the actor reaches.</summary>
    internal const string ReadSupportSpan = "SELECT s.item_id, s.span_start, s.span_end, s.stale_at IS NOT NULL FROM content.annotation_support s WHERE s.id = @id";

    /// <summary>Every reading of an item by its spans of the domain declared, for the copy of the data.</summary>
    internal const string ReadCopySpanReading = "SELECT pg_catalog.to_jsonb(t)::text FROM content.span_reading t ORDER BY id";

    /// <summary>Every row of the annotations of the domain declared, for the copy of the data, each correction after what it corrects.</summary>
    internal const string ReadCopyAnnotation = "SELECT pg_catalog.to_jsonb(t)::text FROM content.annotation t ORDER BY id";

    /// <summary>Every mark of a stale annotation of the domain declared, for the copy of the data.</summary>
    internal const string ReadCopyAnnotationStale = "SELECT pg_catalog.to_jsonb(t)::text FROM content.annotation_stale t ORDER BY id";

    /// <summary>Every span of the support of the annotations of the domain declared, for the copy of the data.</summary>
    internal const string ReadCopyAnnotationSupport = "SELECT pg_catalog.to_jsonb(t)::text FROM content.annotation_support t ORDER BY id";
}
