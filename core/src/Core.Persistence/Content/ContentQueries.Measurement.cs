namespace Core.Persistence.Content;

/// <summary>The statements of the measurements: the readings of a campaign, what was measured before, and what is kept.</summary>
public static partial class ContentQueries
{
    /// <summary>
    /// What the numbers of a campaign depend on: whether it showed a suggestion, the values of the dimensions and the categories in the version it froze, and the annotations left out, the corrections and second
    /// readings and then the stretches, what counts in a divergence, and whether it is closed; no row when the domain declared has no such campaign.
    /// </summary>
    internal const string ReadMeasuredCampaign =
        "SELECT c.suggestion, v.axis_values, (pg_catalog.count(n.id) FILTER (WHERE n.target_kind <> 'span' AND n.not_independent))::integer, "
        + "(pg_catalog.count(n.id) FILTER (WHERE n.target_kind = 'span'))::integer, v.categories, c.counts_categories, c.counts_principal, c.counts_axes, c.closed_at IS NOT NULL FROM content.campaign c "
        + "JOIN content.taxonomy_version v ON v.domain_id = c.domain_id AND v.version = c.taxonomy_version LEFT JOIN content.annotation n ON n.campaign_id = c.id "
        + "WHERE c.id = @campaign GROUP BY c.id, c.suggestion, v.axis_values, v.categories, c.counts_categories, c.counts_principal, c.counts_axes, c.closed_at";

    /// <summary>
    /// The original independent readings of the campaign and the second ones of the items that came back, told apart, each under the code of who read; a correction is neither. The first occurrence is of the item whose every message repeats one
    /// single earlier item. Read by the system, since an annotation of another is hidden from a person.
    /// </summary>
    internal const string ReadCampaignReadings =
        "SELECT n.item_id, p.label, n.provenance, n.categories, n.principal, n.principal_derived, n.axis_values, "
        + "(SELECT CASE WHEN pg_catalog.count(DISTINCT m.first_item_id) = 1 AND pg_catalog.count(*) = (SELECT pg_catalog.count(*) FROM content.replication_occurrence o WHERE o.item_id = n.item_id) "
        + "THEN pg_catalog.min(m.first_item_id) END FROM content.replication_mark m WHERE m.item_id = n.item_id), "
        + "n.not_independent AS second_pass FROM content.annotation n JOIN content.campaign_person p ON p.campaign_id = n.campaign_id AND p.person_id = n.author_id "
        + "WHERE n.campaign_id = @campaign AND n.target_kind <> 'span' AND (NOT n.not_independent OR (" + IsSecondPass + "))";

    /// <summary>How many items were drawn to come back to each person of the campaign, by code, the ones removed from them since included: what was drawn at the opening does not change.</summary>
    internal const string ReadReturning =
        "SELECT p.label, pg_catalog.count(*)::integer FROM content.assignment a JOIN content.campaign_person p ON p.campaign_id = a.campaign_id AND p.person_id = a.person_id "
        + "WHERE a.campaign_id = @campaign AND a.passage = 2 GROUP BY p.label";

    /// <summary>The counts and the digest of the last measurement of the campaign, and whether the readings were ever measured with the replicated messages counted that way; no row before the first.</summary>
    internal const string ReadLastMeasurement =
        "SELECT m.parts, m.base_digest, EXISTS (SELECT 1 FROM content.measurement o WHERE o.campaign_id = m.campaign_id AND o.base_digest = m.base_digest AND o.replicated = @replicated) "
        + "FROM content.measurement m WHERE m.campaign_id = @campaign ORDER BY m.id DESC LIMIT 1";

    /// <summary>The campaign, when the domain declared has it, and the one opened before it, each with its number and what it declared.</summary>
    internal const string ReadCampaignAndTheOneBefore =
        "SELECT c.id, (SELECT pg_catalog.count(*) FROM content.campaign o WHERE o.id <= c.id)::integer, c.domain_id, c.taxonomy_version, c.form, c.credit, c.distance, c.suggestion "
        + "FROM content.campaign c WHERE c.id <= @campaign AND EXISTS (SELECT 1 FROM content.campaign a WHERE a.id = @campaign) ORDER BY c.id DESC LIMIT 2";

    /// <summary>The measurements of the campaign, the last first, each with what the campaign declared.</summary>
    internal const string ReadMeasurements =
        "SELECT m.id, m.domain_id, m.campaign_id, c.taxonomy_version, c.form, m.replicated = 'every', c.credit, c.distance, c.suggestion, m.decimal_places, "
        + "(SELECT pg_catalog.count(*) FROM content.campaign_item i WHERE i.campaign_id = c.id)::integer, c.pairable, m.later_readings, m.span_readings, m.results, m.base_digest, m.measured_at, m.read_twice, m.beside, c.pair_percent = 100 "
        + "FROM content.measurement m JOIN content.campaign c ON c.id = m.campaign_id WHERE m.campaign_id = @campaign ORDER BY m.id DESC";

    /// <summary>Keeps a measurement, by who evaluates the domain; its event goes in the same transaction.</summary>
    internal const string InsertMeasurement =
        "INSERT INTO content.measurement (domain_id, campaign_id, replicated, decimal_places, later_readings, span_readings, results, base_digest, parts, measured_by, read_twice, beside) "
        + "VALUES (@domain, @campaign, @replicated, @places, @later, @spans, @results, @digest, @parts, @person, @twice, @beside) RETURNING id";

    /// <summary>The measurements, for the copy of the data.</summary>
    internal const string ReadCopyMeasurement = "SELECT pg_catalog.to_jsonb(t)::text FROM content.measurement t ORDER BY id";
}
