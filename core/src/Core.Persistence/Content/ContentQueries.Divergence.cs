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

    /// <summary>Writes the resolution, the reading not chosen as the one refused; no row when the divergence is not there, is not of the reading chosen, or its item was emptied.</summary>
    internal const string InsertResolution =
        "INSERT INTO content.resolution (domain_id, divergence_id, chosen_annotation_id, refused_annotation_id, motive, undecided_reason, arbitrated_by) "
        + "SELECT d.domain_id, d.id, @chosen, CASE @chosen WHEN d.first_annotation_id THEN d.second_annotation_id WHEN d.second_annotation_id THEN d.first_annotation_id END, @motive, @reason, @person "
        + "FROM content.divergence d WHERE d.id = @divergence AND (@chosen IS NULL OR @chosen IN (d.first_annotation_id, d.second_annotation_id)) "
        + "AND NOT EXISTS (SELECT 1 FROM content.item_emptied e WHERE e.item_id = d.item_id) RETURNING id";

    /// <summary>
    /// For each item of the campaign that still has its text: its divergence, whether the resolution chose a reading, whether everyone it is assigned to read it, and whether any of its independent
    /// readings decided. Read by the system.
    /// </summary>
    internal const string ReadCampaignStandings =
        CampaignReadings
        + "SELECT i.item_id, d.id, CASE WHEN r.id IS NOT NULL THEN r.chosen_annotation_id IS NOT NULL END, " + WhollyRead + ", "
        + "i.item_id IN (SELECT n.item_id FROM content.annotation n WHERE n.campaign_id = @campaign AND n.target_kind = 'item' AND n.corrects IS NULL AND NOT n.not_independent "
        + "AND n.outcome = 'decided') "
        + "FROM content.campaign_item i LEFT JOIN content.divergence d ON d.campaign_id = i.campaign_id AND d.item_id = i.item_id LEFT JOIN content.resolution r ON r.divergence_id = d.id "
        + "WHERE i.campaign_id = @campaign AND NOT EXISTS (SELECT 1 FROM content.item_emptied e WHERE e.item_id = i.item_id) ORDER BY i.item_id";

    /// <summary>Every divergence of the domain declared, for the copy of the data.</summary>
    internal const string ReadCopyDivergence = "SELECT pg_catalog.to_jsonb(t)::text FROM content.divergence t ORDER BY id";

    /// <summary>Every resolution of the domain declared, for the copy of the data.</summary>
    internal const string ReadCopyResolution = "SELECT pg_catalog.to_jsonb(t)::text FROM content.resolution t ORDER BY id";
}
