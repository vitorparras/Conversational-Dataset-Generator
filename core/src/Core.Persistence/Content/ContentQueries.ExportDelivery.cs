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

    /// <summary>The delivery of a request of the domain declared.</summary>
    internal const string ReadExportDelivery = "SELECT mark, delivered_at, content_digest, archive_digest FROM content.export_delivery WHERE request_id = @request";

    /// <summary>Every delivery of the domain declared, as it is stored, for the copy.</summary>
    internal const string ReadCopyExportDelivery = "SELECT pg_catalog.to_jsonb(t)::text FROM content.export_delivery t ORDER BY id";
}
