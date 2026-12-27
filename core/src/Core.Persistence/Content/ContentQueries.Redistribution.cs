namespace Core.Persistence.Content;

/// <summary>The statements of who holds the items of a campaign, by code, and of what was left without a reader. Read by the system, since an annotation of another is hidden from a person.</summary>
public static partial class ContentQueries
{
    /// <summary>
    /// Each item of the campaign with its text, with each person who was ever given it for a first reading. A person covers the item by having annotated it in the campaign, or by still having it
    /// and annotating in the domain; the item lacks as many readings as people the first draw gave it to, less the ones who cover it.
    /// </summary>
    internal const string ReadAssignmentHolders =
        "WITH member AS MATERIALIZED (SELECT m.person_id, public.function_in(m.person_id, m.domain_id) IS NOT DISTINCT FROM @annotation AS annotates "
        + "FROM content.campaign_person m WHERE m.campaign_id = @campaign), "
        + "reading AS MATERIALIZED (SELECT DISTINCT n.item_id, n.author_id FROM content.annotation n WHERE n.campaign_id = @campaign AND n.target_kind = 'item'), "
        + "held AS MATERIALIZED (SELECT a.item_id, a.person_id, pg_catalog.bool_or(a.seed = c.seed) AS drawn, pg_catalog.bool_or(a.removed_at IS NULL) AS in_force, pg_catalog.max(COALESCE(a.removed_at, 'infinity')) AS left_at "
        + "FROM content.assignment a JOIN content.campaign c ON c.id = a.campaign_id WHERE a.campaign_id = @campaign AND a.passage = 1 "
        + "AND NOT EXISTS (SELECT 1 FROM content.item_emptied e WHERE e.item_id = a.item_id) GROUP BY a.item_id, a.person_id), "
        + "holder AS (SELECT h.item_id, h.person_id, h.drawn, h.in_force, h.left_at, r.author_id IS NOT NULL AS decided, r.author_id IS NOT NULL OR (h.in_force AND m.annotates) AS covers "
        + "FROM held h JOIN member m ON m.person_id = h.person_id LEFT JOIN reading r ON r.item_id = h.item_id AND r.author_id = h.person_id), "
        + "lack AS MATERIALIZED (SELECT o.item_id, pg_catalog.count(*) FILTER (WHERE o.drawn) AS drawn, "
        + "GREATEST(pg_catalog.count(*) FILTER (WHERE o.drawn) - pg_catalog.count(*) FILTER (WHERE o.covers), 0) AS lacking FROM holder o GROUP BY o.item_id) "
        + "SELECT o.item_id, o.person_id, o.in_force, o.left_at, o.decided, o.covers, l.drawn, l.lacking FROM holder o JOIN lack l ON l.item_id = o.item_id";

    /// <summary>Who of the people of the campaign still annotates in the domain, with the code of each.</summary>
    internal const string ReadCampaignReaders =
        "SELECT m.person_id, m.label FROM content.campaign_person m WHERE m.campaign_id = @campaign AND public.function_in(m.person_id, m.domain_id) IS NOT DISTINCT FROM @annotation";

    /// <summary>The last grant of each person of the campaign who no longer annotates in the domain, whether the daily round has already removed what they had or not.</summary>
    internal const string ReadEndedReaderGrants =
        "SELECT pg_catalog.max(g.id) FROM content.campaign_person m JOIN public.domain_grant g ON g.person_id = m.person_id AND g.domain_id = m.domain_id "
        + "WHERE m.campaign_id = @campaign AND public.function_in(m.person_id, m.domain_id) IS DISTINCT FROM @annotation GROUP BY m.person_id";

    /// <summary>
    /// Under each code of the campaign, by code: whether the person still annotates, the items they cover or left, the ones of these drawn for two people, the ones they annotated and the ones
    /// they left. Of the people who no longer cover an item, the last to leave are the ones who left what it lacks, so that the sum over the codes is what the campaign lacks; whoever the daily
    /// round has yet to remove left after the ones it removed.
    /// </summary>
    internal const string ReadAssignmentShares =
        "WITH holder AS (" + ReadAssignmentHolders + "), reader AS MATERIALIZED (" + ReadCampaignReaders + "), "
        + "standing AS (SELECT o.person_id, o.decided, o.covers, NOT o.covers AND pg_catalog.row_number() OVER (PARTITION BY o.item_id, o.covers ORDER BY o.left_at DESC, o.person_id) <= o.lacking AS abandoned, "
        + "o.drawn > 1 AS paired FROM holder o) "
        + "SELECT m.label, EXISTS (SELECT 1 FROM reader r WHERE r.person_id = m.person_id), "
        + "(pg_catalog.count(*) FILTER (WHERE s.covers OR s.abandoned))::integer, (pg_catalog.count(*) FILTER (WHERE s.paired AND (s.covers OR s.abandoned)))::integer, "
        + "(pg_catalog.count(*) FILTER (WHERE s.decided))::integer, (pg_catalog.count(*) FILTER (WHERE s.abandoned))::integer "
        + "FROM content.campaign_person m LEFT JOIN standing s ON s.person_id = m.person_id WHERE m.campaign_id = @campaign GROUP BY m.person_id, m.label ORDER BY m.label";

    /// <summary>How many items of the campaign still have their text, and how many of them the first draw gave to two people; no row when none has it.</summary>
    internal const string ReadAssignedTotals =
        "SELECT pg_catalog.count(DISTINCT o.item_id)::integer, (pg_catalog.count(DISTINCT o.item_id) FILTER (WHERE o.drawn > 1))::integer FROM (" + ReadAssignmentHolders + ") o "
        + "HAVING pg_catalog.count(*) > 0";

    /// <summary>Each item that lacks a reading, how many, and who of the people who still annotate cannot be given it: whoever has it or has already read it, in any campaign or in a trial.</summary>
    internal const string ReadItemsLeft =
        "WITH holder AS MATERIALIZED (" + ReadAssignmentHolders + "), reader AS MATERIALIZED (" + ReadCampaignReaders + ") "
        + "SELECT l.item_id, l.lacking::integer, ARRAY(SELECT r.person_id FROM reader r WHERE "
        + "EXISTS (SELECT 1 FROM holder h WHERE h.item_id = l.item_id AND h.person_id = r.person_id AND h.in_force) "
        + "OR EXISTS (SELECT 1 FROM content.annotation n WHERE n.item_id = l.item_id AND n.author_id = r.person_id)) "
        + "FROM (SELECT DISTINCT o.item_id, o.lacking FROM holder o WHERE o.lacking > 0) l";

    /// <summary>Every seed the items of the campaign were drawn from, with when, the one of the opening first.</summary>
    internal const string ReadCampaignDraws =
        "SELECT d.seed, d.at FROM (SELECT c.seed, c.opened_at AS at, 0 AS place FROM content.campaign c WHERE c.id = @campaign UNION ALL "
        + "SELECT a.seed, pg_catalog.min(a.made_at), 1 FROM content.assignment a JOIN content.campaign c ON c.id = a.campaign_id AND c.seed <> a.seed "
        + "WHERE a.campaign_id = @campaign AND a.passage = 1 GROUP BY a.seed) d ORDER BY d.place, d.at, d.seed";

    /// <summary>Who the code of the campaign is of, the moment of the reading and how many times the person who asks looked it up; no row for a code the campaign does not have.</summary>
    internal const string ReadLabelHolder =
        "SELECT m.person_id, p.name, pg_catalog.clock_timestamp(), (SELECT count(*) FROM public.custody_event e WHERE e.item_kind = 'campaign' AND e.item_id = m.campaign_id "
        + "AND e.step = 'campaign_label_read' AND e.reference = 'pessoa/' || m.person_id AND e.actor_person_id = @asker) "
        + "FROM content.campaign_person m JOIN public.person p ON p.id = m.person_id WHERE m.campaign_id = @campaign AND m.label = @label";
}
