namespace Core.Persistence.Content;

/// <summary>The statements of the assignments: who annotates which item, identifiers and moments, never a word of the material.</summary>
public static partial class ContentQueries
{
    private const string InForce = "a.removed_at IS NULL ";

    /// <summary>The accepted items of the domain declared, or of the one batch or the one item given, that the person does not have yet.</summary>
    internal const string ReadAssignableItems =
        "SELECT l.item_id FROM content.item_listing l JOIN content.ingestion_batch b ON b.id = l.batch_id AND b.state = 'accepted' "
        + "WHERE NOT EXISTS (SELECT 1 FROM content.item_emptied e WHERE e.item_id = l.item_id) "
        + "AND (@batch::bigint IS NULL OR l.batch_id = @batch) AND (@item::bigint IS NULL OR l.item_id = @item) "
        + "AND NOT EXISTS (SELECT 1 FROM content.assignment a WHERE a.item_id = l.item_id AND a.person_id = @person AND " + InForce + ") ORDER BY l.item_id";

    /// <summary>Whether the person annotates in the domain, for an accepted item; no row for any other item.</summary>
    internal const string ReadAssigneeOfItem =
        "SELECT public.function_in(@person, l.domain_id) IS NOT DISTINCT FROM @annotation "
        + "FROM content.item_listing l JOIN content.ingestion_batch b ON b.id = l.batch_id AND b.state = 'accepted' "
        + "WHERE NOT EXISTS (SELECT 1 FROM content.item_emptied e WHERE e.item_id = l.item_id) AND l.item_id = @item";

    /// <summary>Assigns the items to the person, made by the person given or by the rule, with none.</summary>
    internal const string InsertAssignments =
        "INSERT INTO content.assignment (domain_id, person_id, item_id, made_by) SELECT @domain, @person, i.item_id, @by FROM pg_catalog.unnest(@items::bigint[]) AS i (item_id)";

    /// <summary>The assignments in force of the person in the domain declared, of the one item given when one is.</summary>
    internal const string ReadAssignmentsInForce =
        "SELECT a.item_id FROM content.assignment a WHERE a.person_id = @person AND (@item::bigint IS NULL OR a.item_id = @item) AND " + InForce + "ORDER BY a.item_id LIMIT 1";

    /// <summary>The items, among the ones given, assigned to the person, in force, in the domain declared.</summary>
    internal const string ReadAssignedAmong =
        "SELECT a.item_id FROM content.assignment a WHERE a.person_id = @person AND a.item_id = ANY (@items::bigint[]) AND " + InForce;

    /// <summary>Removes the assignments in force of the person in the domain declared, of the one item given when one is; the database puts the moment.</summary>
    internal const string RemoveAssignments =
        "UPDATE content.assignment a SET removed_by = @by WHERE a.person_id = @person AND (@item::bigint IS NULL OR a.item_id = @item) AND " + InForce;

    /// <summary>What the person still has to annotate: assigned, not emptied and with no annotation of theirs on the item; each with whether a draft of theirs stands on it.</summary>
    private const string MyWork =
        "SELECT a.item_id, COALESCE(l.accommodated_into, b.declared_form) AS form, a.made_at, EXISTS (SELECT 1 FROM content.annotation_draft d "
        + "WHERE d.person_id = a.person_id AND d.item_id = a.item_id AND " + DraftStands + ") AS drafted "
        + "FROM content.assignment a JOIN content.item_listing l ON l.item_id = a.item_id JOIN content.ingestion_batch b ON b.id = l.batch_id "
        + "WHERE a.person_id = @person AND " + InForce + "AND NOT EXISTS (SELECT 1 FROM content.item_emptied e WHERE e.item_id = a.item_id) AND " + NotYetAnnotated;

    /// <summary>The assignment has no annotation of its person on the item.</summary>
    private const string NotYetAnnotated =
        "NOT EXISTS (SELECT 1 FROM content.annotation n WHERE n.item_id = a.item_id AND n.author_id = a.person_id AND n.target_kind = 'item')";

    /// <summary>A page of what the person still has to annotate, the longest assigned first; only the items with a draft, or only those without, when one is asked.</summary>
    internal const string ReadMyWork =
        "SELECT w.item_id, w.form, w.made_at, w.drafted FROM (" + MyWork + ") w WHERE @drafted::boolean IS NULL OR w.drafted = @drafted "
        + "ORDER BY w.made_at, w.item_id LIMIT @take OFFSET @skip";

    /// <summary>How many items the person still has to annotate, and how many of them hold a draft; no row when there is none.</summary>
    internal const string ReadMyWorkTotals = "SELECT count(*), count(*) FILTER (WHERE w.drafted) FROM (" + MyWork + ") w HAVING count(*) > 0";

    /// <summary>How many people annotated the item <c>c</c>.</summary>
    private const string AnnotationsMade =
        "(SELECT pg_catalog.count(DISTINCT n.author_id) FROM content.annotation n WHERE n.item_id = c.item_id AND n.target_kind = 'item')::integer";

    /// <summary>How many people the item <c>c</c> is assigned to have not annotated it: only who still annotates in the domain, so a grant that expired stops counting at that moment.</summary>
    private const string AnnotationsMissing =
        "(SELECT pg_catalog.count(*) FROM content.assignment a WHERE a.item_id = c.item_id AND " + InForce
        + "AND public.function_in(a.person_id, a.domain_id) IS NOT DISTINCT FROM @annotation AND " + NotYetAnnotated + ")::integer";

    /// <summary>How many people annotated the item, and how many it is assigned to have not. No row for an item the domain does not hold.</summary>
    internal const string ReadItemProgress = "SELECT " + AnnotationsMade + ", " + AnnotationsMissing + " FROM content.item_listing c WHERE c.item_id = @item";

    /// <summary>How far the annotation of the item <c>c</c> is: none made, closed when nobody is missing, or waiting for another.</summary>
    private const string AnnotationStanding = "CASE WHEN " + AnnotationsMade + " = 0 THEN 'none' WHEN " + AnnotationsMissing + " = 0 THEN 'closed' ELSE 'waiting' END";

    /// <summary>How far the annotation of each of the items given is.</summary>
    internal const string ReadAnnotationStandings = "SELECT c.item_id, " + AnnotationStanding + " FROM content.item_listing c WHERE c.item_id = ANY (@items::bigint[])";

    /// <summary>Every row of the assignments of the domain declared, for the copy of the data.</summary>
    internal const string ReadCopyAssignment = "SELECT pg_catalog.to_jsonb(t)::text FROM content.assignment t ORDER BY id";
}
