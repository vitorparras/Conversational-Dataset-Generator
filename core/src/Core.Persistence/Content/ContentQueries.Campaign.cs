namespace Core.Persistence.Content;

/// <summary>The statements of the campaigns: what was declared, who annotates, which items, and how far the reading went.</summary>
public static partial class ContentQueries
{
    /// <summary>The items a campaign of the form takes when it opens: every one of an accepted batch with a text that can be read.</summary>
    internal const string ReadItemsToAnnotate =
        "SELECT l.item_id FROM content.item_listing l JOIN content.ingestion_batch b ON b.id = l.batch_id AND b.state = 'accepted' "
        + "WHERE COALESCE(l.accommodated_into, b.declared_form) = @form AND EXISTS (SELECT 1 FROM content.item_cleared c WHERE c.item_id = l.item_id) "
        + "AND NOT EXISTS (SELECT 1 FROM content.item_emptied e WHERE e.item_id = l.item_id)";

    /// <summary>How many items a campaign of the form would take now; no row with none.</summary>
    internal const string ReadItemCountToAnnotate = "SELECT pg_catalog.count(*) FROM (" + ReadItemsToAnnotate + ") i HAVING pg_catalog.count(*) > 0";

    /// <summary>Who annotates in the domain, by name.</summary>
    internal const string ReadAnnotators =
        "SELECT p.id, p.name FROM public.person p WHERE public.function_in(p.id, @domain) IS NOT DISTINCT FROM @annotation ORDER BY p.name";

    /// <summary>Whether a campaign is open in the domain declared; no row with none open.</summary>
    internal const string ReadCampaignIsOpen = "SELECT true FROM content.campaign c WHERE c.closed_at IS NULL";

    /// <summary>The campaign open in the domain declared or, with none open, the last one closed; its number counts the campaigns of the domain.</summary>
    internal const string ReadLatestCampaign =
        "SELECT c.id, (SELECT pg_catalog.count(*) FROM content.campaign o WHERE o.id <= c.id)::integer, c.taxonomy_version, c.form, c.pair_percent, c.repeat_percent, c.repeat_days, "
        + "c.counts_categories, c.counts_principal, c.counts_axes, c.suggestion, c.stop_on, c.floor_percent, c.opened_at, c.closed_at, c.lacking FROM content.campaign c ORDER BY c.id DESC LIMIT 1";

    /// <summary>The people of the campaign, by name.</summary>
    internal const string ReadCampaignPeople =
        "SELECT m.person_id, p.name FROM content.campaign_person m JOIN public.person p ON p.id = m.person_id WHERE m.campaign_id = @campaign ORDER BY p.name";

    /// <summary>
    /// The items of the campaign that still have their text, and how many of them are decided: read at least once, and by everyone of the campaign who still annotates. Read by the system, since
    /// an annotation of another is hidden from a person; no row when none is left.
    /// </summary>
    internal const string ReadCampaignProgress =
        "WITH reader AS MATERIALIZED (SELECT m.person_id FROM content.campaign_person m WHERE m.campaign_id = @campaign "
        + "AND public.function_in(m.person_id, m.domain_id) IS NOT DISTINCT FROM @annotation), "
        + "reading AS (SELECT n.item_id, pg_catalog.count(DISTINCT n.author_id) FILTER (WHERE n.author_id IN (SELECT r.person_id FROM reader r)) AS readers "
        + "FROM content.annotation n WHERE n.campaign_id = @campaign AND n.target_kind = 'item' GROUP BY n.item_id) "
        + "SELECT pg_catalog.count(*)::integer, (pg_catalog.count(*) FILTER (WHERE d.readers = (SELECT pg_catalog.count(*) FROM reader)))::integer "
        + "FROM content.campaign_item i LEFT JOIN reading d ON d.item_id = i.item_id "
        + "WHERE i.campaign_id = @campaign AND NOT EXISTS (SELECT 1 FROM content.item_emptied e WHERE e.item_id = i.item_id) HAVING pg_catalog.count(*) > 0";

    /// <summary>Whether the campaign open in the domain declared shows a suggestion; no row with none open.</summary>
    internal const string ReadCampaignSuggestion = "SELECT c.suggestion FROM content.campaign c WHERE c.closed_at IS NULL";

    /// <summary>The version of the taxonomy the campaign open in the domain declared froze; no row with none open.</summary>
    internal const string ReadCampaignVersion = "SELECT c.taxonomy_version FROM content.campaign c WHERE c.domain_id = @domain AND c.closed_at IS NULL";

    /// <summary>Opens the campaign; the database keeps one open per domain.</summary>
    internal const string InsertCampaign =
        "INSERT INTO content.campaign (domain_id, taxonomy_version, form, pair_percent, repeat_percent, repeat_days, counts_categories, counts_principal, counts_axes, suggestion, stop, stop_on, "
        + "floor_percent, seed, opened_by) VALUES (@domain, @version, @form, @pair, @repeat, @days, @categories, @principal, @axes, @suggestion, "
        + "CASE WHEN @until::date IS NULL THEN 'all_decided' ELSE 'date' END, @until, @floor, @seed, @person) RETURNING id";

    /// <summary>Writes who annotates in the campaign, in the transaction that opens it.</summary>
    internal const string InsertCampaignPeople =
        "INSERT INTO content.campaign_person (domain_id, campaign_id, person_id) SELECT @domain, @campaign, p.person_id FROM pg_catalog.unnest(@people::bigint[]) AS p (person_id)";

    /// <summary>Writes the items of the campaign, in the transaction that opens it.</summary>
    internal const string InsertCampaignItems =
        "INSERT INTO content.campaign_item (domain_id, campaign_id, item_id) SELECT @domain, @campaign, i.item_id FROM pg_catalog.unnest(@items::bigint[]) AS i (item_id)";

    /// <summary>Closes the campaign open under the identifier, with how many items still lacked a reading; no row when it is not open.</summary>
    internal const string CloseCampaign = "UPDATE content.campaign c SET closed_by = @person, lacking = @lacking WHERE c.id = @campaign AND c.closed_at IS NULL RETURNING c.id";

    /// <summary>Every campaign of the domain declared, for the copy of the data.</summary>
    internal const string ReadCopyCampaign = "SELECT pg_catalog.to_jsonb(t)::text FROM content.campaign t ORDER BY id";

    /// <summary>Who annotates in every campaign of the domain declared, for the copy of the data.</summary>
    internal const string ReadCopyCampaignPerson = "SELECT pg_catalog.to_jsonb(t)::text FROM content.campaign_person t ORDER BY id";

    /// <summary>The items of every campaign of the domain declared, for the copy of the data.</summary>
    internal const string ReadCopyCampaignItem = "SELECT pg_catalog.to_jsonb(t)::text FROM content.campaign_item t ORDER BY id";
}
