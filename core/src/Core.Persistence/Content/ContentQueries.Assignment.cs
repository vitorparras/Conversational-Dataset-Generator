namespace Core.Persistence.Content;

/// <summary>The statements of the assignments: who annotates which item, identifiers and moments, never a word of the material.</summary>
public static partial class ContentQueries
{
    private const string InForce = "a.removed_at IS NULL ";

    /// <summary>The last campaign of the domain, open or closed: one that another followed gives nobody anything any more.</summary>
    internal const string ReadLastCampaign = "SELECT c.id FROM content.campaign c ORDER BY c.id DESC LIMIT 1";

    private const string OfLastCampaign = "a.campaign_id = (" + ReadLastCampaign + ") ";

    /// <summary>
    /// Assigns the items of the campaign to the person, in the order given and after the ones the person already has in it, as a first reading, and then the ones that come back, as a second; a
    /// campaign out of reach is refused, never skipped.
    /// </summary>
    internal const string InsertAssignments =
        "INSERT INTO content.assignment (domain_id, person_id, item_id, made_by, campaign_id, position, passage, seed) SELECT @domain, @person, i.item_id, @by, @campaign, "
        + "i.place::integer + COALESCE((SELECT pg_catalog.max(p.position) FROM content.assignment p WHERE p.campaign_id = @campaign AND p.person_id = @person), 0), "
        + "CASE WHEN i.place <= pg_catalog.cardinality(@items::bigint[]) THEN 1 ELSE 2 END, @seed "
        + "FROM pg_catalog.unnest(@items::bigint[] || @returning::bigint[]) WITH ORDINALITY AS i (item_id, place)";

    /// <summary>Whether the item is assigned to the person in the last campaign of the domain declared; no row when it is not.</summary>
    internal const string ReadAssignmentsInForce =
        "SELECT a.item_id FROM content.assignment a WHERE a.person_id = @person AND a.item_id = @item AND " + InForce + "AND " + OfLastCampaign + "LIMIT 1";

    /// <summary>The items, among the ones given, of a material the person has at least one item of in the last campaign of the domain declared.</summary>
    internal const string ReadItemsReached =
        "SELECT l.item_id FROM content.item_listing l WHERE l.item_id = ANY (@items::bigint[]) AND EXISTS (SELECT 1 FROM content.assignment a "
        + "JOIN content.item_listing o ON o.item_id = a.item_id WHERE o.batch_id = l.batch_id AND a.person_id = @person AND " + InForce + "AND " + OfLastCampaign + ")";

    /// <summary>Whether the person has an assignment to remove in the domain declared, in any campaign; no row with none.</summary>
    internal const string ReadRemovableAssignments =
        "SELECT a.item_id FROM content.assignment a WHERE a.person_id = @person AND " + InForce + "LIMIT 1";

    /// <summary>Removes the assignments in force of the person in the domain declared; the database puts the moment.</summary>
    internal const string RemoveAssignments =
        "UPDATE content.assignment a SET removed_by = @by WHERE a.person_id = @person AND " + InForce;

    /// <summary>That the annotation <c>n</c> is of the person of the assignment <c>a</c>, of its item and in its campaign.</summary>
    private const string OfAssignment =
        "n.campaign_id = a.campaign_id AND n.item_id = a.item_id AND n.author_id = a.person_id AND n.target_kind = 'item' ";

    /// <summary>
    /// The items in the queue of the person, once each: the ones they never recorded in the last campaign, what comes back to them once the interval of the campaign <c>c</c> has passed since they
    /// did, and one recorded while their draft <c>d</c> of the whole material stands on it. A reading by spans counts as a recording until its text changes, and then
    /// the item comes back as never recorded. A draft of the whole begun before the item was due holds its return for as long as it stands, or the item would open for more than the whole again under the eyes of the person.
    /// </summary>
    internal const string ReadMyQueue =
        "SELECT a.item_id, a.person_id, a.made_at, a.position, a.passage, r.times, c.closed_at FROM content.assignment a JOIN content.campaign c ON c.id = a.campaign_id "
        + "CROSS JOIN LATERAL (SELECT pg_catalog.count(*) AS times, pg_catalog.min(m.recorded_at) + pg_catalog.make_interval(days => c.repeat_days) AS due FROM ("
        + "SELECT n.recorded_at FROM content.annotation n WHERE " + OfAssignment + "AND n.corrects IS NULL UNION ALL SELECT g.recorded_at FROM content.span_reading g "
        + "WHERE g.campaign_id = a.campaign_id AND g.item_id = a.item_id AND g.author_id = a.person_id AND g.stale_at IS NULL) m) r "
        + "LEFT JOIN content.annotation_draft d ON d.person_id = a.person_id AND d.item_id = a.item_id AND d.whole AND " + DraftStands + " "
        + "CROSS JOIN LATERAL (SELECT (r.times = 1 AND r.due <= pg_catalog.now() AND (d.saved_at IS NULL OR d.begun_at >= r.due) AND EXISTS (SELECT 1 FROM content.assignment s "
        + "WHERE s.campaign_id = a.campaign_id AND s.person_id = a.person_id AND s.item_id = a.item_id AND s.passage = 2 AND s.removed_at IS NULL)) IS TRUE AS back) b "
        + "WHERE a.person_id = @person AND " + InForce + "AND " + OfLastCampaign + "AND CASE a.passage WHEN 1 THEN r.times = 0 OR (d.saved_at IS NOT NULL AND NOT b.back) ELSE b.back END";

    /// <summary>How the item is in the queue of the person, by the number of its <c>ItemReach</c>; no row when it is not in it.</summary>
    internal const string ReadItemReach =
        "SELECT CASE WHEN a.passage = 2 THEN 3 WHEN a.times = 0 THEN 2 ELSE 1 END FROM (" + ReadMyQueue + ") a WHERE a.item_id = @item";

    /// <summary>The queue of the person in the campaign open, but for the items emptied, each with whether a draft of theirs stands on it.</summary>
    internal const string ReadMyAssignments =
        "SELECT a.item_id, COALESCE(l.accommodated_into, b.declared_form) AS form, a.position, EXISTS (SELECT 1 FROM content.annotation_draft d "
        + "WHERE d.person_id = a.person_id AND d.item_id = a.item_id AND " + DraftStands + ") AS drafted "
        + "FROM (" + ReadMyQueue + ") a JOIN content.item_listing l ON l.item_id = a.item_id JOIN content.ingestion_batch b ON b.id = l.batch_id "
        + "WHERE a.closed_at IS NULL AND NOT EXISTS (SELECT 1 FROM content.item_emptied e WHERE e.item_id = a.item_id)";

    /// <summary>A page of <see cref="ReadMyAssignments"/>, in the order drawn for the person; only the items with a draft, or only those without, when one is asked.</summary>
    internal const string ReadMyWork =
        "SELECT w.item_id, w.form, w.drafted FROM (" + ReadMyAssignments + ") w WHERE @drafted::boolean IS NULL OR w.drafted = @drafted "
        + "ORDER BY w.position LIMIT @take OFFSET @skip";

    /// <summary>How many items the person still has to annotate, and how many of them hold a draft; no row when there is none.</summary>
    internal const string ReadMyWorkTotals = "SELECT count(*), count(*) FILTER (WHERE w.drafted) FROM (" + ReadMyAssignments + ") w HAVING count(*) > 0";

    /// <summary>
    /// Of each item, how many people annotated it, and how many it is assigned to for a first reading in the last campaign have not in it: only who still annotates in the domain counts as missing, so a grant
    /// that expired stops counting at that moment.
    /// </summary>
    internal const string ReadItemsProgress =
        "SELECT l.item_id, l.batch_id, (SELECT pg_catalog.count(DISTINCT n.author_id) FROM content.annotation n WHERE n.item_id = l.item_id AND n.target_kind = 'item')::integer AS decided, "
        + "(SELECT pg_catalog.count(*) FROM content.assignment a WHERE a.item_id = l.item_id AND a.passage = 1 AND " + InForce + "AND " + OfLastCampaign
        + "AND public.function_in(a.person_id, a.domain_id) IS NOT DISTINCT FROM @annotation "
        + "AND NOT EXISTS (SELECT 1 FROM content.annotation n WHERE " + OfAssignment + "))::integer AS lacking "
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

    /// <summary>
    /// How far each item is: none decided; what became of its divergence, when there is one; waiting for another; undecidable when nobody who read it decided; or closed.
    /// The divergence and the readings are of the last campaign of the item, and are never told of an item that lost its text. A correction and the second reading of an item that came back do not count,
    /// and the one of who knew the item from another campaign does.
    /// </summary>
    // The campaigns of a domain are few, and each is asked for the item by its index.
    internal const string ReadItemsStanding =
        "SELECT p.item_id, CASE WHEN p.decided = 0 THEN 'none' ELSE coalesce("
        + "(SELECT CASE WHEN r.id IS NULL THEN 'divergence' WHEN r.chosen_annotation_id IS NULL THEN 'undecidable' ELSE 'resolved' END FROM content.divergence d "
        + "LEFT JOIN content.resolution r ON r.divergence_id = d.id WHERE d.item_id = p.item_id AND d.campaign_id = p.campaign AND " + DivergenceKeepsItsText + "), "
        + "CASE WHEN p.lacking > 0 THEN 'waiting' WHEN (SELECT pg_catalog.bool_or(n.outcome = 'decided') FROM content.annotation n WHERE n.item_id = p.item_id AND n.campaign_id = p.campaign AND n.target_kind = 'item' "
        + "AND n.corrects IS NULL AND NOT " + IsSecondPass + "AND n.item_id NOT IN (" + ReadEmptiedItems + ")) IS FALSE THEN 'undecidable' ELSE 'closed' END) END AS standing "
        + "FROM (SELECT g.item_id, g.decided, g.lacking, (SELECT o.id FROM content.campaign o WHERE EXISTS "
        + "(SELECT 1 FROM content.campaign_item i WHERE i.campaign_id = o.id AND i.item_id = g.item_id) ORDER BY o.id DESC LIMIT 1) AS campaign FROM (" + ReadItemsProgress + ") g) p";

    /// <summary>Every row of the assignments of the domain declared, for the copy of the data.</summary>
    internal const string ReadCopyAssignment = "SELECT pg_catalog.to_jsonb(t)::text FROM content.assignment t ORDER BY id";
}
