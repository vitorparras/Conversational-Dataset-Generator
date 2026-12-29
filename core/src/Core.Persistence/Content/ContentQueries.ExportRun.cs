namespace Core.Persistence.Content;

/// <summary>The statements of the productions of an export.</summary>
public static partial class ContentQueries
{
    /// <summary>Sends the export to be produced in the name of the person, which the database takes only from who asked for it and while its approval holds; no row when one of the same request is still open.</summary>
    internal const string InsertExportRun =
        "INSERT INTO content.export_run (domain_id, request_id, asked_by) VALUES (@domain, @request, @person) ON CONFLICT (request_id) WHERE ended_at IS NULL DO NOTHING RETURNING id";

    /// <summary>The production of the request that is still open.</summary>
    internal const string ReadOpenExportRun = "SELECT id FROM content.export_run WHERE request_id = @request AND ended_at IS NULL";

    /// <summary>The oldest open production of the domain declared.</summary>
    internal const string ReadExportRunToMake = "SELECT id, request_id FROM content.export_run WHERE ended_at IS NULL ORDER BY id LIMIT 1";

    /// <summary>The last production of the request, as it stands.</summary>
    internal const string ReadLastExportRun =
        "SELECT id, ended_at, stopped_at, content_digest, seal_sequence FROM content.export_run WHERE request_id = @request ORDER BY id DESC LIMIT 1";

    /// <summary>The campaign the production is of.</summary>
    internal const string ReadExportRunCampaign = "SELECT r.campaign_id FROM content.export_run u JOIN content.export_request r ON r.id = u.request_id WHERE u.id = @id";

    /// <summary>One row when an export of the domain was ever produced, and none when not.</summary>
    internal const string ReadWhetherProduced = "SELECT true FROM content.export_run WHERE domain_id = @domain AND content_digest IS NOT NULL LIMIT 1";

    /// <summary>The first of the checks of the chain, which a tampering still to be decided on stops, of the seal and of the request that stops an open production of the set given, by the clock of the database; 0 when neither does, and no row when it is not open.</summary>
    internal const string ReadExportRunStop =
        "SELECT CASE WHEN public.export_tampering_pending(u.domain_id) THEN 1 WHEN public.export_accepted_seal(u.request_id) IS NULL THEN 2 WHEN r.selection_digest <> @selection OR NOT public.export_approval_holds(u.request_id) THEN 3 ELSE 0 END "
        + "FROM content.export_run u JOIN content.export_request r ON r.id = u.request_id WHERE u.id = @id AND u.ended_at IS NULL";

    /// <summary>Closes an open production, ready or stopped, dated by the database, which adds the seal accepted, and answers the request and what the chain is to say of it; no row when it is not open.</summary>
    internal const string CloseExportRun =
        "UPDATE content.export_run AS u SET state = CASE WHEN @stopped::integer IS NULL THEN 'ready' ELSE 'blocked' END, stopped_at = @stopped, "
        + "content_digest = CASE WHEN @stopped::integer IS NULL THEN @content END, core_version = @core, sanitization_version = @sanitization "
        + "WHERE u.id = @id AND u.ended_at IS NULL RETURNING u.request_id, public.export_run_reference(u)";

    /// <summary>Every production of the domain declared, as it is stored, for the copy.</summary>
    internal const string ReadCopyExportRun = "SELECT pg_catalog.to_jsonb(t)::text FROM content.export_run t ORDER BY id";
}
