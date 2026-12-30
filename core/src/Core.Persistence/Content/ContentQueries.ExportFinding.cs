namespace Core.Persistence.Content;

/// <summary>The statements of what the audit found in the files of an export.</summary>
public static partial class ContentQueries
{
    /// <summary>Keeps the places found by a production, but for those of an item already emptied; one already kept for the same files stays as it is.</summary>
    internal const string InsertExportFindings =
        "INSERT INTO content.export_finding (domain_id, request_id, files_digest, item_id, file, record, part, span_start, span_end, kind) "
        + "SELECT @domain::integer, (SELECT request_id FROM content.export_run WHERE id = @run), @digest, t.id, f.file, f.record, f.part, f.span_start, f.span_end, f.kind "
        + "FROM unnest(@files::text[], @records::integer[], @parts::integer[], @starts::integer[], @ends::integer[], @kinds::text[], @codes::text[]) "
        + "AS f (file, record, part, span_start, span_end, kind, code) LEFT JOIN content.item_text t ON t.code = f.code WHERE t.emptied_at IS NULL ON CONFLICT DO NOTHING";

    /// <summary>The places released for the request in the files of the digest given.</summary>
    internal const string ReadReleasedExportFindings =
        "SELECT file, record, part, span_start, span_end, kind FROM content.export_finding WHERE request_id = @request AND files_digest = @digest AND released_at IS NOT NULL ORDER BY id";

    /// <summary>
    /// What was found in the files the request was last stopped by. Files that came back to what they were before keep the rows they had, so the last rows only count while something of them
    /// was still to be released when the last production stopped by the audit began.
    /// </summary>
    internal const string ReadExportFindings =
        "SELECT f.id, f.item_id, f.file, f.record, f.part, f.span_start, f.span_end, f.kind, t.code, f.released_at IS NOT NULL "
        + "FROM content.export_finding f LEFT JOIN content.item_text t ON t.id = f.item_id "
        + "WHERE f.request_id = @request AND f.files_digest = (SELECT l.files_digest FROM content.export_finding l WHERE l.request_id = @request "
        + "ORDER BY (l.released_at IS NULL OR l.released_at >= (SELECT max(r.started_at) FROM content.export_run r WHERE r.request_id = @request AND r.stopped_at = 10)) DESC, l.id DESC LIMIT 1) "
        + "ORDER BY f.id";

    /// <summary>A row when the person approved the request and the approval holds, as the database judges it when they release.</summary>
    internal const string ReadExportReleaser =
        "SELECT 1 FROM content.export_decision d WHERE d.request_id = @request AND d.decided_by = @person AND public.export_approval_holds(d.request_id)";

    /// <summary>Releases a finding of the request in the name of the person, dated by the database, which takes it only from who approved, and answers what the chain is to say of it; no row when it is not there or was already released.</summary>
    internal const string CloseExportFinding =
        "UPDATE content.export_finding SET released_by = @person, reason = @reason WHERE id = @id AND request_id = @request AND released_by IS NULL RETURNING 'achado=' || id || ';motivo=' || reason";

    /// <summary>Takes away what was found in an item, as it is emptied.</summary>
    internal const string RemoveExportFindings = "DELETE FROM content.export_finding WHERE item_id = @id";

    /// <summary>Every finding of the domain declared, as it is stored, for the copy.</summary>
    internal const string ReadCopyExportFinding = "SELECT pg_catalog.to_jsonb(t)::text FROM content.export_finding t ORDER BY id";
}
