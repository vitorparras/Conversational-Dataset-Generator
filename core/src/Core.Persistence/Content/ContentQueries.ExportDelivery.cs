namespace Core.Persistence.Content;

/// <summary>The statements of the delivery of an export.</summary>
public static partial class ContentQueries
{
    /// <summary>The campaign and the digest of the set of a request of the domain declared.</summary>
    internal const string ReadExportToDeliver = "SELECT campaign_id, selection_digest FROM content.export_request WHERE id = @request";

    /// <summary>Keeps the delivery of the last production of the request in the name of the person, dated and bounded by the database, which refuses a second one, and answers what the chain is to say of it.</summary>
    internal const string InsertExportDelivery =
        "INSERT INTO content.export_delivery AS d (domain_id, request_id, run_id, delivered_by, mark, condition, content_digest, archive_digest) "
        + "VALUES (@domain, @request, (SELECT pg_catalog.max(id) FROM content.export_run WHERE request_id = @request), @person, @mark, @condition, @content, @archive) "
        + "RETURNING public.export_delivery_reference(d)";

    /// <summary>The production delivered of a request of the domain declared, or the last one, and the delivery; apart from the request, which is decided on without them.</summary>
    internal const string ReadExportProductionAndDelivery =
        "SELECT u.id, u.ended_at, u.stopped_at, u.content_digest, u.seal_sequence, v.mark, v.delivered_at, v.archive_digest "
        + "FROM content.export_request r LEFT JOIN content.export_delivery v ON v.request_id = r.id "
        + "LEFT JOIN content.export_run u ON u.id = coalesce(v.run_id, (SELECT pg_catalog.max(l.id) FROM content.export_run l WHERE l.request_id = r.id)) WHERE r.id = @id";

    /// <summary>Every delivery of the domain declared, as it is stored, for the copy.</summary>
    internal const string ReadCopyExportDelivery = "SELECT pg_catalog.to_jsonb(t)::text FROM content.export_delivery t ORDER BY id";
}
