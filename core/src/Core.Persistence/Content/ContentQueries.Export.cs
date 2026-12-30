namespace Core.Persistence.Content;

/// <summary>The statements of what would leave of a campaign: digests, codes and counts, and never a text.</summary>
public static partial class ContentQueries
{
    /// <summary>The domain and the version of the campaign, the reports still open on its items and the annotations of a span left behind by a new text. Read by the system.</summary>
    internal const string ReadExportCampaign =
        "SELECT d.name, c.taxonomy_version, "
        + "(SELECT pg_catalog.count(*) FROM content.personal_data_report r JOIN content.campaign_item i ON i.item_id = r.item_id WHERE i.campaign_id = c.id AND r.state = 'open')::integer, "
        + "(SELECT pg_catalog.count(*) FROM content.annotation_stale s JOIN content.annotation n ON n.id = s.annotation_id WHERE n.campaign_id = c.id)::integer "
        + "FROM content.campaign c JOIN public.domain d ON d.id = c.domain_id WHERE c.id = @campaign";

    /// <summary>The version of the campaign and every other one its annotations name, each with what it declares. Read by the system.</summary>
    internal const string ReadExportVersions =
        "SELECT u.version, v.categories, v.category_digests, v.axis_values, v.document IS NOT NULL FROM (SELECT c.domain_id, c.taxonomy_version AS version FROM content.campaign c WHERE c.id = @campaign "
        + "UNION SELECT n.domain_id, n.taxonomy_version FROM content.annotation n WHERE n.campaign_id = @campaign) u "
        + "LEFT JOIN content.taxonomy_version v ON v.domain_id = u.domain_id AND v.version = u.version ORDER BY u.version";

    /// <summary>
    /// For each item of the campaign: its code, the condition of its batch, the digest of its text as it is kept, sealed, whether the text is held, the digest of its readings and of its resolution, the
    /// categories it ended with, every label its readings carry and why the reading the resolution chose did not decide. It ends with that reading alone, which may carry no category, or, with no
    /// resolution, with every one that decided, no other corrects and is not a second passage. A reading of the whole conversation is of each of its items. Read by the system.
    /// </summary>
    internal const string ReadExportItems =
        "WITH reading AS MATERIALIZED (SELECT n.item_id, n.id, n.categories, n.axis_values, n.target_kind = 'item' AND n.outcome = 'decided' "
        + "AND NOT EXISTS (SELECT 1 FROM content.annotation o WHERE o.corrects = n.id) AND NOT " + IsSecondPass + " AS stands FROM content.annotation n WHERE n.campaign_id = @campaign AND n.item_id IS NOT NULL "
        + "UNION ALL SELECT l.item_id, n.id, n.categories, n.axis_values, false FROM content.annotation n JOIN content.item_listing l ON l.batch_id = n.batch_id WHERE n.campaign_id = @campaign AND n.item_id IS NULL), "
        + "read AS MATERIALIZED (SELECT g.item_id, pg_catalog.string_agg(g.id::text, ',' ORDER BY g.id) AS ids, pg_catalog.string_agg(DISTINCT g.categories, E'\\n') FILTER (WHERE g.stands) AS categories, "
        + "pg_catalog.string_agg(DISTINCT pg_catalog.concat_ws(E'\\n', g.categories, g.axis_values), E'\\n') AS labels FROM reading g GROUP BY g.item_id) "
        + "SELECT i.item_id, t.code, b.condition, pg_catalog.encode(pg_catalog.sha256(pg_catalog.convert_to(COALESCE(t.pseudonymized_text::text, ''), 'UTF8')), 'hex'), "
        + "NOT EXISTS (SELECT 1 FROM content.item_emptied e WHERE e.item_id = i.item_id) AND NOT EXISTS (SELECT 1 FROM content.item_cleared k WHERE k.item_id = i.item_id AND k.version = t.sanitization_version), "
        + "pg_catalog.encode(pg_catalog.sha256(pg_catalog.convert_to(pg_catalog.concat_ws('|', COALESCE(g.ids, ''), r.id), 'UTF8')), 'hex'), CASE WHEN r.id IS NULL THEN g.categories ELSE a.categories END, g.labels, a.undecided_reason "
        + "FROM content.campaign_item i JOIN content.item_text t ON t.id = i.item_id JOIN content.ingestion_batch b ON b.id = t.batch_id LEFT JOIN read g ON g.item_id = i.item_id "
        + "LEFT JOIN content.divergence d ON d.campaign_id = i.campaign_id AND d.item_id = i.item_id LEFT JOIN content.resolution r ON r.divergence_id = d.id "
        + "LEFT JOIN content.annotation a ON a.id = r.chosen_annotation_id WHERE i.campaign_id = @campaign ORDER BY i.item_id";
}
