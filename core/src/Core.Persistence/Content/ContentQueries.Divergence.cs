namespace Core.Persistence.Content;

/// <summary>The statements of the divergences: the readings compared, the divergence opened, its resolution, and where each item stands.</summary>
public static partial class ContentQueries
{
    /// <summary>The independent readings of the item in the campaign, as they were first written. Read by the system, since an annotation of another is hidden from a person.</summary>
    internal const string ReadIndependentReadings =
        "SELECT n.id, n.author_id, n.categories, n.principal, n.principal_derived, n.axis_values FROM content.annotation n "
        + "WHERE n.campaign_id = @campaign AND n.item_id = @item AND n.target_kind = 'item' AND n.corrects IS NULL AND NOT n.not_independent ORDER BY n.id";

    /// <summary>What the campaign declared that counts as a divergence: the set of categories, the principal and each dimension.</summary>
    internal const string ReadCountedInDivergence = "SELECT c.counts_categories, c.counts_principal, c.counts_axes FROM content.campaign c WHERE c.id = @campaign";

    /// <summary>Opens the divergence of the item between its two readings; the database keeps one per item and campaign.</summary>
    internal const string InsertDivergence =
        "INSERT INTO content.divergence (domain_id, campaign_id, item_id, first_annotation_id, second_annotation_id, differs) VALUES (@domain, @campaign, @item, @first, @second, @differs) RETURNING id";

    /// <summary>The two readings of a divergence, lower number first; no row when the divergence is not there or its item was emptied.</summary>
    internal const string ReadDivergencePair =
        "SELECT d.first_annotation_id, d.second_annotation_id FROM content.divergence d WHERE d.id = @divergence "
        + "AND NOT EXISTS (SELECT 1 FROM content.item_emptied e WHERE e.item_id = d.item_id)";

    /// <summary>Writes the resolution, with the reading not chosen as the one refused; the database keeps one per divergence.</summary>
    internal const string InsertResolution =
        "INSERT INTO content.resolution (domain_id, divergence_id, chosen_annotation_id, refused_annotation_id, motive, undecided_reason, arbitrated_by) "
        + "VALUES (@domain, @divergence, @chosen, @refused, @motive, @reason, @person) RETURNING id";

    /// <summary>
    /// For each item of the campaign that still has its text: its divergence, whether the resolution chose a reading, whether it was read at least once and by everyone it is assigned to who still annotates, and whether any of its independent
    /// readings decided. Read by the system.
    /// </summary>
    internal const string ReadCampaignStandings =
        "WITH reader AS MATERIALIZED (SELECT m.person_id FROM content.campaign_person m WHERE m.campaign_id = @campaign "
        + "AND public.function_in(m.person_id, m.domain_id) IS NOT DISTINCT FROM @annotation), "
        + "reading AS MATERIALIZED (SELECT DISTINCT n.item_id, n.author_id FROM content.annotation n WHERE n.campaign_id = @campaign AND n.target_kind = 'item') "
        + "SELECT i.item_id, d.id AS divergence, CASE WHEN r.id IS NOT NULL THEN r.chosen_annotation_id IS NOT NULL END AS chose, "
        + "(i.item_id IN (SELECT g.item_id FROM reading g) AND i.item_id NOT IN ("
        + "SELECT a.item_id FROM content.assignment a WHERE a.campaign_id = @campaign AND " + InForce + "AND a.person_id IN (SELECT p.person_id FROM reader p) "
        + "AND (a.item_id, a.person_id) NOT IN (SELECT g.item_id, g.author_id FROM reading g))) AS read, "
        + "i.item_id IN (SELECT n.item_id FROM content.annotation n WHERE n.campaign_id = @campaign AND n.target_kind = 'item' AND n.corrects IS NULL AND NOT n.not_independent "
        + "AND n.outcome = 'decided') AS decided "
        + "FROM content.campaign_item i LEFT JOIN content.divergence d ON d.campaign_id = i.campaign_id AND d.item_id = i.item_id LEFT JOIN content.resolution r ON r.divergence_id = d.id "
        + "WHERE i.campaign_id = @campaign AND NOT EXISTS (SELECT 1 FROM content.item_emptied e WHERE e.item_id = i.item_id) ORDER BY i.item_id";

    /// <summary>Every divergence of the domain declared, for the copy of the data.</summary>
    internal const string ReadCopyDivergence = "SELECT pg_catalog.to_jsonb(t)::text FROM content.divergence t ORDER BY id";

    /// <summary>Every resolution of the domain declared, for the copy of the data.</summary>
    internal const string ReadCopyResolution = "SELECT pg_catalog.to_jsonb(t)::text FROM content.resolution t ORDER BY id";
}
