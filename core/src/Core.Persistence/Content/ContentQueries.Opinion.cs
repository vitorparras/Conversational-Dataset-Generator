namespace Core.Persistence.Content;

/// <summary>The statements of the opinions on the set of a campaign: what is recorded of each item, the digest of the set, and what is kept.</summary>
public static partial class ContentQueries
{
    /// <summary>
    /// For each item of the campaign: how many people it was asked of, how many read it, whether it lost its text, whether its readings diverged, whether the resolution chose one that decided, whether
    /// any decided, and the reasons for not deciding, of the resolution or of the reading it chose when there is one. Of an item drawn for two only the readings independent of each other count; the corrections never do. Read by the system.
    /// </summary>
    internal const string ReadCampaignItems =
        "WITH pair AS MATERIALIZED (" + ReadDrawnPairs + "), "
        + "reading AS MATERIALIZED (SELECT n.item_id, pg_catalog.count(DISTINCT n.author_id) AS readers, pg_catalog.count(DISTINCT n.author_id) FILTER (WHERE NOT n.not_independent) AS independent, "
        + "COALESCE(bool_or(n.outcome = 'decided') FILTER (WHERE NOT n.not_independent), bool_or(n.outcome = 'decided')) AS decided, "
        + "COALESCE(array_agg(DISTINCT n.undecided_reason) FILTER (WHERE NOT n.not_independent), array_agg(DISTINCT n.undecided_reason)) AS reasons "
        + "FROM content.annotation n WHERE n.campaign_id = @campaign AND n.target_kind = 'item' AND n.corrects IS NULL GROUP BY n.item_id) "
        + "SELECT i.item_id, CASE WHEN p.item_id IS NULL THEN 1 ELSE 2 END, COALESCE(CASE WHEN p.item_id IS NULL THEN g.readers ELSE g.independent END, 0)::integer, "
        + "EXISTS (SELECT 1 FROM content.item_emptied e WHERE e.item_id = i.item_id), d.id IS NOT NULL, CASE WHEN r.id IS NOT NULL THEN COALESCE(a.outcome = 'decided', false) END, "
        + "COALESCE(g.decided, false), CASE WHEN r.id IS NOT NULL THEN COALESCE(r.undecided_reason, a.undecided_reason) ELSE pg_catalog.array_to_string(g.reasons, E'\\n') END "
        + "FROM content.campaign_item i LEFT JOIN pair p ON p.item_id = i.item_id LEFT JOIN reading g ON g.item_id = i.item_id "
        + "LEFT JOIN content.divergence d ON d.campaign_id = i.campaign_id AND d.item_id = i.item_id LEFT JOIN content.resolution r ON r.divergence_id = d.id "
        + "LEFT JOIN content.annotation a ON a.id = r.chosen_annotation_id WHERE i.campaign_id = @campaign ORDER BY i.item_id";

    /// <summary>
    /// The digest of the set of the campaign: when it closed, each item with the digest of its text as it is kept, sealed, the annotations, the resolutions and the last measurement. A key wrapped again
    /// leaves the text as it is, so it changes nothing here. A resolution that chose a reading that did not decide is marked, since an opinion may have counted it as resolved; one of an item emptied is not, since no opinion counts it. Read by the system.
    /// </summary>
    internal const string ReadSetDigest =
        "SELECT pg_catalog.encode(pg_catalog.sha256(pg_catalog.convert_to(pg_catalog.concat_ws(E'\\n', c.id, COALESCE(EXTRACT(epoch FROM c.closed_at)::text, ''), "
        + "COALESCE((SELECT pg_catalog.string_agg(i.item_id || ':' || COALESCE(pg_catalog.encode(pg_catalog.sha256(pg_catalog.convert_to(t.pseudonymized_text::text, 'UTF8')), 'hex'), ''), ',' ORDER BY i.item_id) "
        + "FROM content.campaign_item i LEFT JOIN content.item_text t ON t.id = i.item_id WHERE i.campaign_id = c.id), ''), "
        + "COALESCE((SELECT pg_catalog.string_agg(n.id::text, ',' ORDER BY n.id) FROM content.annotation n WHERE n.campaign_id = c.id), ''), "
        + "COALESCE((SELECT pg_catalog.string_agg(r.id || CASE WHEN a.outcome = 'undecided' AND NOT EXISTS (SELECT 1 FROM content.item_emptied e WHERE e.item_id = d.item_id) THEN ':undecided' ELSE '' END, ',' ORDER BY r.id) "
        + "FROM content.resolution r JOIN content.divergence d ON d.id = r.divergence_id LEFT JOIN content.annotation a ON a.id = r.chosen_annotation_id WHERE d.campaign_id = c.id), ''), "
        + "COALESCE((SELECT pg_catalog.max(m.id)::text FROM content.measurement m WHERE m.campaign_id = c.id), '')), 'UTF8')), 'hex') FROM content.campaign c WHERE c.id = @campaign";

    /// <summary>The opinions on the campaign, the first one first.</summary>
    internal const string ReadOpinions = "SELECT o.opinion, o.set_digest, o.issued_at FROM content.readiness_opinion o WHERE o.campaign_id = @campaign ORDER BY o.id";

    /// <summary>Keeps an opinion, by who evaluates the domain; its event goes in the same transaction.</summary>
    internal const string InsertOpinion =
        "INSERT INTO content.readiness_opinion (domain_id, campaign_id, opinion, set_digest, issued_by) VALUES (@domain, @campaign, @opinion, @digest, @person) RETURNING id";

    /// <summary>The opinions, for the copy of the data.</summary>
    internal const string ReadCopyOpinions = "SELECT pg_catalog.to_jsonb(t)::text FROM content.readiness_opinion t ORDER BY id";
}
