namespace Core.Persistence.Content;

/// <summary>The statements of the requests to export, whose recipient and contract are stored and read sealed.</summary>
public static partial class ContentQueries
{
    /// <summary>Keeps a request in the name of the person, dated by the database, which refuses a campaign that is not of the domain declared or is still open.</summary>
    internal const string InsertExportRequest =
        "INSERT INTO content.export_request (domain_id, campaign_id, condition, leaves_out, selection_digest, counts, recipient, contract, dek_epoch, dek_wrapped, requested_by) "
        + "VALUES (@domain, @campaign, @condition, @leaves_out, @digest, @counts, @recipient, @contract, @epoch, @wrapped, @person) RETURNING id";

    /// <summary>The campaign of the domain declared that closed last, its number in it and whether no other opened after it. Read by the system.</summary>
    internal const string ReadLastClosedCampaign =
        "SELECT c.id, (SELECT pg_catalog.count(*) FROM content.campaign o WHERE o.id <= c.id)::integer, c.taxonomy_version, c.closed_at, "
        + "NOT EXISTS (SELECT 1 FROM content.campaign o WHERE o.id > c.id) FROM content.campaign c WHERE c.closed_at IS NOT NULL ORDER BY c.id DESC LIMIT 1";

    /// <summary>A page of the requests of the domain declared, the newest first, with nothing that is sealed: with each, its check and which of the items it names were emptied since.</summary>
    internal const string ReadExportRequests =
        "SELECT r.id, (r.counts::jsonb ->> 'items')::integer, r.requested_at, r.check_outcome, r.check_findings, "
        + "ARRAY(SELECT t.id FROM content.item_text t WHERE t.emptied_at IS NOT NULL AND t.id IN (SELECT NULLIF(pg_catalog.split_part(f.found, ':', 1), '')::bigint "
        + "FROM pg_catalog.unnest(pg_catalog.string_to_array(r.check_findings, ',')) AS f (found))) FROM content.export_request r ORDER BY r.id DESC LIMIT @size OFFSET @skip";

    /// <summary>How many requests the domain declared has; no row when it has none, as with no domain declared.</summary>
    internal const string ReadExportRequestTotal = "SELECT pg_catalog.count(*) FROM content.export_request HAVING pg_catalog.count(*) > 0";

    /// <summary>The oldest request of the domain declared with no result of its check. Read by the system.</summary>
    internal const string ReadExportRequestToCheck =
        "SELECT id, campaign_id, condition, leaves_out, selection_digest FROM content.export_request WHERE check_outcome IS NULL ORDER BY id LIMIT 1";

    /// <summary>Writes the result of the check of a request that has none, with each finding by the number of its item.</summary>
    internal const string CloseExportRequestCheck =
        "UPDATE content.export_request SET check_outcome = @outcome, check_findings = (SELECT pg_catalog.string_agg(COALESCE(t.id::text, '') || ':' || f.kind, ',' ORDER BY f.place) "
        + "FROM pg_catalog.unnest(@codes::text[], @kinds::text[]) WITH ORDINALITY AS f (code, kind, place) LEFT JOIN content.item_text t ON t.code = f.code) WHERE id = @id AND check_outcome IS NULL";

    /// <summary>Every request of the domain declared, as it is stored, for the copy.</summary>
    internal const string ReadCopyExportRequest = "SELECT pg_catalog.to_jsonb(t)::text FROM content.export_request t ORDER BY id";

    /// <summary>The keys of the requests wrapped under an older epoch, a page at a time.</summary>
    internal const string ReadOlderExportRequestKeys = "SELECT id, dek_epoch, dek_wrapped FROM content.export_request WHERE dek_epoch < @newest ORDER BY id LIMIT 500";

    /// <summary>The keys of the requests after the one given, a batch at a time.</summary>
    internal const string ReadExportRequestKeysAfter = "SELECT id, dek_epoch, dek_wrapped FROM content.export_request WHERE id > @after ORDER BY id LIMIT @batch";

    /// <summary>Wraps again the key of a request.</summary>
    internal const string RewrapExportRequestKey = "UPDATE content.export_request SET dek_epoch = @epoch, dek_wrapped = @wrapped WHERE id = @id";
}
