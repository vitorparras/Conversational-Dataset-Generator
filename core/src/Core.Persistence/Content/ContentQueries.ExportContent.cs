namespace Core.Persistence.Content;

/// <summary>The statements of what the files of an export are made of, but the texts: each is read by the system, with every number exchanged for a code before it leaves the reader.</summary>
public static partial class ContentQueries
{
    /// <summary>
    /// Where each of the items given stands: its material, its form, its place in it and the versions it went through. What repeats is the item whose every message repeats one single earlier item, which is
    /// marked with itself.
    /// </summary>
    internal const string ReadExportStructure =
        "SELECT t.id, t.batch_id, COALESCE(t.accommodated_into, b.declared_form), t.position, t.replies_to, t.said_at, t.author_marker, t.sanitization_version, t.model_version, "
        + "(SELECT CASE WHEN pg_catalog.count(DISTINCT m.first_item_id) = 1 AND pg_catalog.count(*) = (SELECT pg_catalog.count(*) FROM content.replication_occurrence o WHERE o.item_id = t.id) "
        + "THEN pg_catalog.min(m.first_item_id) END FROM content.replication_mark m WHERE m.item_id = t.id) "
        + "FROM content.item_text t JOIN content.ingestion_batch b ON b.id = t.batch_id WHERE t.id = ANY (@items::bigint[]) ORDER BY t.id";

    /// <summary>
    /// The map of each of the items given and, of the ones in a conversation, of every item of the same material: whether it stands alone, what it stands with and its map, none when it has none.
    /// </summary>
    internal const string ReadExportMaps =
        "WITH placed AS (SELECT t.id, t.batch_id, COALESCE(COALESCE(t.accommodated_into, b.declared_form) = 'comment', false) AS loose "
        + "FROM content.item_text t JOIN content.ingestion_batch b ON b.id = t.batch_id WHERE t.batch_id IN (SELECT g.batch_id FROM content.item_text g WHERE g.id = ANY (@items::bigint[]))) "
        + "SELECT p.id, p.loose, CASE WHEN p.loose THEN p.id ELSE p.batch_id END, m.id FROM placed p LEFT JOIN content.reversal_map m ON m.item_id = p.id AND m.emptied_at IS NULL "
        + "WHERE p.id = ANY (@items::bigint[]) OR NOT p.loose ORDER BY p.id";

    /// <summary>
    /// Every reading of the campaign but the ones of a span, each under the code of who read, with the spans that support it and how many of them were left behind by a new text. A reading of somebody the campaign
    /// does not name brings no code.
    /// </summary>
    internal const string ReadExportReadings =
        "SELECT n.item_id, n.batch_id, p.label, " + IsSecondPass + ", n.not_independent, n.provenance <> 'created', n.categories, n.principal, COALESCE(n.principal_derived, false), n.axis_values, "
        + "n.undecided_reason, n.support_whole, n.scope_first_item, n.scope_last_item, n.scope_neighbour_read, n.scope_items_read, s.items, s.starts, s.ends, s.stale "
        + "FROM content.annotation n LEFT JOIN content.campaign_person p ON p.campaign_id = n.campaign_id AND p.person_id = n.author_id CROSS JOIN LATERAL ("
        + "SELECT pg_catalog.array_agg(u.item_id ORDER BY u.item_id, u.span_start) FILTER (WHERE u.stale_at IS NULL) AS items, "
        + "pg_catalog.array_agg(u.span_start ORDER BY u.item_id, u.span_start) FILTER (WHERE u.stale_at IS NULL) AS starts, "
        + "pg_catalog.array_agg(u.span_end ORDER BY u.item_id, u.span_start) FILTER (WHERE u.stale_at IS NULL) AS ends, "
        + "(pg_catalog.count(*) FILTER (WHERE u.stale_at IS NOT NULL))::integer AS stale FROM content.annotation_support u WHERE u.annotation_id = n.id) s "
        + "WHERE n.campaign_id = @campaign AND n.target_kind <> 'span' ORDER BY n.id";

    /// <summary>What arbitration decided in the campaign: the item, the code of whose reading was chosen, the motive and the reason of the taxonomy.</summary>
    internal const string ReadExportResolutions =
        "SELECT d.item_id, p.label, r.motive, r.undecided_reason FROM content.resolution r JOIN content.divergence d ON d.id = r.divergence_id LEFT JOIN content.annotation a ON a.id = r.chosen_annotation_id "
        + "LEFT JOIN content.campaign_person p ON p.campaign_id = d.campaign_id AND p.person_id = a.author_id WHERE d.campaign_id = @campaign ORDER BY d.item_id";

    /// <summary>What the campaign declared, its seed, what its draw named the items by and the whole text of its version.</summary>
    internal const string ReadExportRules =
        "SELECT c.form, c.pair_percent, c.repeat_percent, c.repeat_days, c.floor_percent, c.counts_categories, c.counts_principal, c.counts_axes, c.boundary_tolerance, c.credit, c.distance, c.arbitration, "
        + "c.suggestion, c.stop, c.seed, c.drawn_by = 'code', v.document FROM content.campaign c "
        + "JOIN content.taxonomy_version v ON v.domain_id = c.domain_id AND v.version = c.taxonomy_version WHERE c.id = @campaign";

    /// <summary>The code of each person of the campaign, and whether an item was taken from them before it closed: what happens to them later changes nothing.</summary>
    internal const string ReadExportPeople =
        "SELECT p.label, EXISTS (SELECT 1 FROM content.assignment a WHERE a.campaign_id = c.id AND a.person_id = p.person_id AND a.removed_at < c.closed_at) "
        + "FROM content.campaign_person p JOIN content.campaign c ON c.id = p.campaign_id WHERE c.id = @campaign ORDER BY p.label";

    /// <summary>
    /// Every item drawn, as the draw found it: the codes of who had read it and whether a message of it was repeated. What was read or accepted after the campaign opened did not count in the draw, and is not told here.
    /// </summary>
    internal const string ReadExportDrawn =
        "SELECT i.item_id, ARRAY(SELECT DISTINCT p.label FROM content.annotation n JOIN content.campaign_person p ON p.campaign_id = c.id AND p.person_id = n.author_id "
        + "WHERE n.item_id = i.item_id AND n.recorded_at < c.opened_at ORDER BY p.label), "
        + "EXISTS (SELECT 1 FROM content.replication_mark m JOIN content.ingestion_batch b ON b.id = m.batch_id WHERE m.item_id = i.item_id AND b.closed_at <= c.opened_at) "
        + "FROM content.campaign_item i JOIN content.campaign c ON c.id = i.campaign_id WHERE c.id = @campaign ORDER BY i.item_id";
}
