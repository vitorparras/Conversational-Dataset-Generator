namespace Core.Persistence.Content;

/// <summary>The statements of the requests to export, whose recipient and contract are stored and read sealed.</summary>
public static partial class ContentQueries
{
    /// <summary>Keeps a request in the name of the person, dated by the database; no row for a campaign that is not of the domain declared or is still open.</summary>
    internal const string InsertExportRequest =
        "INSERT INTO content.export_request (domain_id, campaign_id, condition, leaves_out, selection_digest, counts, recipient, contract, dek_epoch, dek_wrapped, requested_by) "
        + "SELECT c.domain_id, c.id, @condition, @leaves_out, @digest, @counts, @recipient, @contract, @epoch, @wrapped, @person "
        + "FROM content.campaign c WHERE c.id = @campaign AND c.closed_at IS NOT NULL RETURNING id";

    /// <summary>Every request of the domain declared, as it is stored, for the copy.</summary>
    internal const string ReadCopyExportRequest = "SELECT pg_catalog.to_jsonb(t)::text FROM content.export_request t ORDER BY id";

    /// <summary>The keys of the requests wrapped under an older epoch, a page at a time.</summary>
    internal const string ReadOlderExportRequestKeys = "SELECT id, dek_epoch, dek_wrapped FROM content.export_request WHERE dek_epoch < @newest ORDER BY id LIMIT 500";

    /// <summary>The keys of the requests after the one given, a batch at a time.</summary>
    internal const string ReadExportRequestKeysAfter = "SELECT id, dek_epoch, dek_wrapped FROM content.export_request WHERE id > @after ORDER BY id LIMIT @batch";

    /// <summary>Wraps again the key of a request.</summary>
    internal const string RewrapExportRequestKey = "UPDATE content.export_request SET dek_epoch = @epoch, dek_wrapped = @wrapped WHERE id = @id";
}
