namespace Core.Persistence.Content;

/// <summary>The statements of the campaigns: what was declared, who annotates, which items, and how far the reading went.</summary>
public static partial class ContentQueries
{
    /// <summary>The items a campaign of the form takes when it opens: every one of an accepted batch with a text that can be read.</summary>
    internal const string ReadItemsToAnnotate =
        "SELECT l.item_id FROM content.item_listing l JOIN content.ingestion_batch b ON b.id = l.batch_id AND b.state = 'accepted' "
        + "WHERE COALESCE(l.accommodated_into, b.declared_form) = @form AND EXISTS (SELECT 1 FROM content.item_cleared c WHERE c.item_id = l.item_id) "
        + "AND NOT EXISTS (SELECT 1 FROM content.item_emptied e WHERE e.item_id = l.item_id)";

    /// <summary>
    /// Who, among the people given, has read each of the items given: whoever annotated it or read it by its spans, in any campaign or in a trial. Read by the system, since an annotation of another is
    /// hidden from a person.
    /// </summary>
    internal const string ReadItemReaders =
        "SELECT DISTINCT n.item_id, n.author_id FROM content.annotation n WHERE n.item_id = ANY (@items::bigint[]) AND n.author_id = ANY (@people::bigint[]) "
        + "UNION SELECT g.item_id, g.author_id FROM content.span_reading g WHERE g.item_id = ANY (@items::bigint[]) AND g.author_id = ANY (@people::bigint[])";

    /// <summary>The items, among the ones given, with a message that appears in another item too; the first to have it is marked as the others are.</summary>
    internal const string ReadReplicatedItems = "SELECT DISTINCT m.item_id FROM content.replication_mark m WHERE m.item_id = ANY (@items::bigint[])";

    /// <summary>Who annotates in the domain declared, by name; nobody with none declared.</summary>
    internal const string ReadAnnotators =
        "SELECT p.id, p.name FROM public.person p WHERE public.function_in(p.id, (SELECT public.declared_domain())) = @annotation ORDER BY p.name";

    /// <summary>The campaign open in the domain declared, and whether it shows a suggestion; no row with none open.</summary>
    internal const string ReadOpenCampaign = "SELECT c.id, c.suggestion FROM content.campaign c WHERE c.closed_at IS NULL";

    /// <summary>The campaign open in the domain declared or, with none open, the last one closed, with whether a divergence was left to resolve when it closed; its number counts the campaigns of the domain.</summary>
    internal const string ReadLatestCampaign =
        "SELECT c.id, (SELECT pg_catalog.count(*) FROM content.campaign o WHERE o.id <= c.id)::integer, c.taxonomy_version, c.form, c.pair_percent, c.repeat_percent, c.repeat_days, "
        + "c.counts_categories, c.counts_principal, c.counts_axes, c.suggestion, c.stop_on, c.floor_percent, c.opened_at, c.closed_at, c.lacking, "
        + "EXISTS (SELECT 1 FROM content.divergence d WHERE d.campaign_id = c.id AND NOT EXISTS (SELECT 1 FROM content.resolution r WHERE r.divergence_id = d.id AND r.resolved_at <= c.closed_at) "
        + "AND NOT EXISTS (SELECT 1 FROM public.custody_event e WHERE e.item_kind = 'item_text' AND e.item_id = d.item_id AND e.step = 'item_emptied' AND e.occurred_at <= c.closed_at)), "
        + "(SELECT pg_catalog.count(*) FROM content.campaign_item i WHERE i.campaign_id = c.id)::integer, c.drawn_by = 'code' "
        + "FROM content.campaign c ORDER BY c.id DESC LIMIT 1";

    /// <summary>The people of the campaign, by name.</summary>
    internal const string ReadCampaignPeople =
        "SELECT m.person_id, p.name FROM content.campaign_person m JOIN public.person p ON p.id = m.person_id WHERE m.campaign_id = @campaign ORDER BY p.name";

    /// <summary>
    /// The items of the campaign that still have their text, how many of them are decided, wholly read and with no divergence left to resolve, how many are in divergence, wholly read or not, and
    /// how many still lack a reading. Read by the system, since an annotation of another is hidden from a person; no row when none is left.
    /// </summary>
    internal const string ReadCampaignProgress =
        "SELECT pg_catalog.count(*)::integer, (pg_catalog.count(*) FILTER (WHERE s.read AND NOT s.diverges))::integer, (pg_catalog.count(*) FILTER (WHERE s.diverges))::integer, "
        + "(pg_catalog.count(*) FILTER (WHERE NOT s.read))::integer "
        + "FROM (SELECT t.read, t.divergence IS NOT NULL AND t.chose IS NULL AS diverges FROM (" + ReadCampaignStandings + ") t) s HAVING pg_catalog.count(*) > 0";

    /// <summary>The version of the taxonomy the campaign open in the domain declared froze; no row with none open.</summary>
    internal const string ReadCampaignVersion = "SELECT c.taxonomy_version FROM content.campaign c WHERE c.domain_id = @domain AND c.closed_at IS NULL";

    /// <summary>Opens the campaign; the database keeps one open per domain.</summary>
    internal const string InsertCampaign =
        "INSERT INTO content.campaign (domain_id, taxonomy_version, form, pair_percent, repeat_percent, repeat_days, counts_categories, counts_principal, counts_axes, suggestion, stop, stop_on, "
        + "floor_percent, seed, drawn_by, pairable, opened_by) VALUES (@domain, @version, @form, @pair, @repeat, @days, @categories, @principal, @axes, @suggestion, "
        + "CASE WHEN @until::date IS NULL THEN 'all_decided' ELSE 'date' END, @until, @floor, @seed, 'code', @pairable, @person) RETURNING id";

    /// <summary>Writes who annotates in the campaign, each under the code drawn for them, in the transaction that opens it.</summary>
    internal const string InsertCampaignPeople =
        "INSERT INTO content.campaign_person (domain_id, campaign_id, person_id, label) SELECT @domain, @campaign, p.person_id, p.label "
        + "FROM ROWS FROM (pg_catalog.unnest(@people::bigint[]), pg_catalog.unnest(@labels::text[])) AS p (person_id, label)";

    /// <summary>Writes the items of the campaign, in the transaction that opens it.</summary>
    internal const string InsertCampaignItems =
        "INSERT INTO content.campaign_item (domain_id, campaign_id, item_id) SELECT @domain, @campaign, i.item_id FROM pg_catalog.unnest(@items::bigint[]) AS i (item_id)";

    /// <summary>The name each item of the campaign is drawn by: its code or, in a campaign opened before the items had one, its number.</summary>
    internal const string ReadDrawnNames =
        "SELECT i.item_id, CASE c.drawn_by WHEN 'code' THEN l.code ELSE i.item_id::text END FROM content.campaign_item i JOIN content.campaign c ON c.id = i.campaign_id "
        + "JOIN content.item_listing l ON l.item_id = i.item_id WHERE i.campaign_id = @campaign";

    /// <summary>Closes the campaign open under the identifier, with how many items still lacked a reading; no row when it is not open.</summary>
    internal const string CloseCampaign = "UPDATE content.campaign c SET closed_by = @person, lacking = @lacking WHERE c.id = @campaign AND c.closed_at IS NULL RETURNING c.id";

    /// <summary>
    /// What was declared and what was read twice in the campaign: the percentage declared, the items of the campaign, the ones the pairs could come from, the ones drawn for two people and the ones two people annotated. The draw is the
    /// assignments under the seed of the campaign, removed later or not.
    /// </summary>
    internal const string ReadCampaignPairing =
        "SELECT c.pair_percent, (SELECT pg_catalog.count(*) FROM content.campaign_item i WHERE i.campaign_id = c.id)::integer, c.pairable, (SELECT pg_catalog.count(*) FROM (" + ReadDrawnPairs + ") d)::integer, "
        + "(SELECT pg_catalog.count(*) FROM (SELECT n.item_id FROM content.annotation n WHERE n.campaign_id = c.id AND n.target_kind = 'item' "
        + "GROUP BY n.item_id HAVING pg_catalog.count(DISTINCT n.author_id) > 1) r)::integer FROM content.campaign c WHERE c.id = @campaign";

    /// <summary>For each category of the version of the campaign, in its order, how many of the items drawn for two people have it in an annotation no other corrects, the second reading of an item that came back aside; zero for one left out.</summary>
    internal const string ReadPairedCategories =
        "WITH marked AS MATERIALIZED (SELECT DISTINCT n.item_id, g.category FROM content.annotation n "
        + "CROSS JOIN LATERAL pg_catalog.unnest(pg_catalog.string_to_array(n.categories, E'\\n')) AS g (category) "
        + "WHERE n.campaign_id = @campaign AND n.target_kind = 'item' AND n.item_id IN (" + ReadDrawnPairs + ") "
        + "AND NOT EXISTS (SELECT 1 FROM content.annotation o WHERE o.corrects = n.id) AND NOT " + IsSecondPass + ") "
        + "SELECT k.category, (SELECT pg_catalog.count(*) FROM marked m WHERE m.category = k.category)::integer FROM content.campaign c "
        + "JOIN content.taxonomy_version v ON v.domain_id = c.domain_id AND v.version = c.taxonomy_version CROSS JOIN LATERAL (SELECT pg_catalog.regexp_replace(t.entry, '^.*/', ''), t.place "
        + "FROM pg_catalog.unnest(pg_catalog.string_to_array(v.categories, E'\\n')) WITH ORDINALITY AS t (entry, place)) AS k (category, place) WHERE c.id = @campaign ORDER BY k.place";

    /// <summary>The items drawn to come back to each person, of every campaign.</summary>
    internal const string ReadItemsReturning = "SELECT r.campaign_id, r.person_id, r.item_id FROM content.assignment r WHERE r.passage = 2";

    /// <summary>Whether the annotation <c>n</c> is what its author read again in an item that came back to them, instead of a correction or of the reading of an item known from before.</summary>
    private const string IsSecondPass =
        "(n.not_independent AND n.corrects IS NULL AND n.target_kind = 'item' AND (n.campaign_id, n.author_id, n.item_id) IN (" + ReadItemsReturning + ")) ";

    /// <summary>The items of the campaign that the draw gave to two people.</summary>
    internal const string ReadDrawnPairs =
        "SELECT a.item_id FROM content.assignment a JOIN content.campaign s ON s.id = a.campaign_id AND s.seed = a.seed "
        + "WHERE a.campaign_id = @campaign AND a.passage = 1 GROUP BY a.item_id HAVING pg_catalog.count(DISTINCT a.person_id) > 1";

    /// <summary>Every campaign of the domain declared, for the copy of the data.</summary>
    internal const string ReadCopyCampaign = "SELECT pg_catalog.to_jsonb(t)::text FROM content.campaign t ORDER BY id";

    /// <summary>Who annotates in every campaign of the domain declared, for the copy of the data.</summary>
    internal const string ReadCopyCampaignPerson = "SELECT pg_catalog.to_jsonb(t)::text FROM content.campaign_person t ORDER BY id";

    /// <summary>The items of every campaign of the domain declared, for the copy of the data.</summary>
    internal const string ReadCopyCampaignItem = "SELECT pg_catalog.to_jsonb(t)::text FROM content.campaign_item t ORDER BY id";
}
