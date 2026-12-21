namespace Core.Persistence.Content;

/// <summary>The statements of the assignments: who annotates which item, identifiers and moments, never a word of the material.</summary>
public static partial class ContentQueries
{
    private const string InForce = "a.removed_at IS NULL ";

    /// <summary>The last campaign of the domain, open or closed: one that another followed gives nobody anything any more.</summary>
    internal const string ReadLastCampaign = "SELECT c.id FROM content.campaign c ORDER BY c.id DESC LIMIT 1";

    private const string OfLastCampaign = "a.campaign_id = (" + ReadLastCampaign + ") ";

    /// <summary>The campaign open that has the item and the person; no row with none.</summary>
    internal const string ReadCampaignOfItem =
        "SELECT c.id FROM content.campaign c JOIN content.campaign_item i ON i.campaign_id = c.id AND i.item_id = @item "
        + "JOIN content.campaign_person m ON m.campaign_id = c.id AND m.person_id = @person WHERE c.closed_at IS NULL";

    /// <summary>Whether the person annotates in the domain, for an accepted item; no row for any other item.</summary>
    internal const string ReadAssigneeOfItem =
        "SELECT public.function_in(@person, l.domain_id) IS NOT DISTINCT FROM @annotation "
        + "FROM content.item_listing l JOIN content.ingestion_batch b ON b.id = l.batch_id AND b.state = 'accepted' "
        + "WHERE NOT EXISTS (SELECT 1 FROM content.item_emptied e WHERE e.item_id = l.item_id) AND l.item_id = @item";

    /// <summary>Assigns the items of the campaign to the person, in the order given and after the ones the person already has in it, as a first reading; a campaign out of reach is refused, never skipped.</summary>
    internal const string InsertAssignments =
        "INSERT INTO content.assignment (domain_id, person_id, item_id, made_by, campaign_id, position, passage, seed) SELECT @domain, @person, i.item_id, @by, @campaign, "
        + "i.place::integer + COALESCE((SELECT pg_catalog.max(p.position) FROM content.assignment p WHERE p.campaign_id = @campaign AND p.person_id = @person), 0), 1, "
        + "(SELECT c.seed FROM content.campaign c WHERE c.id = @campaign) FROM pg_catalog.unnest(@items::bigint[]) WITH ORDINALITY AS i (item_id, place)";

    /// <summary>Whether the item is assigned to the person in the last campaign of the domain declared; no row when it is not.</summary>
    internal const string ReadAssignmentsInForce =
        "SELECT a.item_id FROM content.assignment a WHERE a.person_id = @person AND a.item_id = @item AND " + InForce + "AND " + OfLastCampaign + "LIMIT 1";

    /// <summary>The items, among the ones given, of a material the person has at least one item of in the last campaign of the domain declared.</summary>
    internal const string ReadItemsReached =
        "SELECT l.item_id FROM content.item_listing l WHERE l.item_id = ANY (@items::bigint[]) AND EXISTS (SELECT 1 FROM content.assignment a "
        + "JOIN content.item_listing o ON o.item_id = a.item_id WHERE o.batch_id = l.batch_id AND a.person_id = @person AND " + InForce + "AND " + OfLastCampaign + ")";

    /// <summary>Whether the person has an assignment to remove in the domain declared, in any campaign, of the one item given when one is; no row with none.</summary>
    internal const string ReadRemovableAssignments =
        "SELECT a.item_id FROM content.assignment a WHERE a.person_id = @person AND (@item::bigint IS NULL OR a.item_id = @item) AND " + InForce + "LIMIT 1";

    /// <summary>Removes the assignments in force of the person in the domain declared, of the one item given when one is; the database puts the moment.</summary>
    internal const string RemoveAssignments =
        "UPDATE content.assignment a SET removed_by = @by WHERE a.person_id = @person AND (@item::bigint IS NULL OR a.item_id = @item) AND " + InForce;

    /// <summary>What the person still has to annotate in the campaign open: assigned, not emptied and with no annotation of theirs on the item in it; each with whether a draft of theirs stands on it.</summary>
    internal const string ReadMyAssignments =
        "SELECT a.item_id, COALESCE(l.accommodated_into, b.declared_form) AS form, a.position, EXISTS (SELECT 1 FROM content.annotation_draft d "
        + "WHERE d.person_id = a.person_id AND d.item_id = a.item_id AND " + DraftStands + ") AS drafted "
        + "FROM content.assignment a JOIN content.item_listing l ON l.item_id = a.item_id JOIN content.ingestion_batch b ON b.id = l.batch_id "
        + "JOIN content.campaign c ON c.id = a.campaign_id AND c.closed_at IS NULL "
        + "WHERE a.person_id = @person AND " + InForce + "AND NOT EXISTS (SELECT 1 FROM content.item_emptied e WHERE e.item_id = a.item_id) "
        + "AND NOT EXISTS (SELECT 1 FROM content.annotation n WHERE n.campaign_id = c.id AND n.item_id = a.item_id AND n.author_id = a.person_id AND n.target_kind = 'item')";

    /// <summary>A page of <see cref="ReadMyAssignments"/>, in the order drawn for the person; only the items with a draft, or only those without, when one is asked.</summary>
    internal const string ReadMyWork =
        "SELECT w.item_id, w.form, w.drafted FROM (" + ReadMyAssignments + ") w WHERE @drafted::boolean IS NULL OR w.drafted = @drafted "
        + "ORDER BY w.position LIMIT @take OFFSET @skip";

    /// <summary>How many items the person still has to annotate, and how many of them hold a draft; no row when there is none.</summary>
    internal const string ReadMyWorkTotals = "SELECT count(*), count(*) FILTER (WHERE w.drafted) FROM (" + ReadMyAssignments + ") w HAVING count(*) > 0";

    /// <summary>
    /// Of each item, how many people annotated it, and how many it is assigned to in the last campaign have not in it: only who still annotates in the domain counts as missing, so a grant
    /// that expired stops counting at that moment.
    /// </summary>
    internal const string ReadItemsProgress =
        "SELECT l.item_id, l.batch_id, (SELECT pg_catalog.count(DISTINCT n.author_id) FROM content.annotation n WHERE n.item_id = l.item_id AND n.target_kind = 'item')::integer AS decided, "
        + "(SELECT pg_catalog.count(*) FROM content.assignment a WHERE a.item_id = l.item_id AND " + InForce + "AND " + OfLastCampaign
        + "AND public.function_in(a.person_id, a.domain_id) IS NOT DISTINCT FROM @annotation "
        + "AND NOT EXISTS (SELECT 1 FROM content.annotation n WHERE n.campaign_id = a.campaign_id AND n.item_id = a.item_id AND n.author_id = a.person_id AND n.target_kind = 'item'))::integer AS lacking "
        + "FROM content.item_listing l";

    /// <summary>How many people annotated the item, and how many it is assigned to have not. No row for an item the domain does not hold.</summary>
    internal const string ReadItemProgress = "SELECT i.decided, i.lacking FROM (" + ReadItemsProgress + ") i WHERE i.item_id = @item";

    /// <summary>
    /// The decisions on the items of an accepted material and the ones on it as a whole, apart: the items not emptied, the ones everyone they are assigned to decided, the decisions on
    /// them, and how many people decided the whole, null for a material not annotated as a whole. No row for a material the domain does not hold.
    /// </summary>
    internal const string ReadMaterialProgress =
        "SELECT pg_catalog.count(i.item_id)::integer, (pg_catalog.count(*) FILTER (WHERE i.decided > 0 AND i.lacking = 0))::integer, coalesce(pg_catalog.sum(i.decided), 0)::integer, "
        + "CASE WHEN EXISTS (" + ReadWholeMaterial + ") THEN (SELECT pg_catalog.count(DISTINCT n.author_id) FROM content.annotation n WHERE n.batch_id = b.id)::integer END "
        + "FROM content.ingestion_batch b LEFT JOIN (" + ReadItemsProgress + ") i ON i.batch_id = b.id "
        + "AND NOT EXISTS (SELECT 1 FROM content.item_emptied e WHERE e.item_id = i.item_id) WHERE b.id = @id AND b.state = 'accepted' GROUP BY b.id";

    /// <summary>How far the progress <c>p</c> is: none decided, closed when nobody is lacking, or waiting for another.</summary>
    private const string Standing = "CASE WHEN p.decided = 0 THEN 'none' WHEN p.lacking = 0 THEN 'closed' ELSE 'waiting' END";

    /// <summary>Every row of the assignments of the domain declared, for the copy of the data.</summary>
    internal const string ReadCopyAssignment = "SELECT pg_catalog.to_jsonb(t)::text FROM content.assignment t ORDER BY id";
}
