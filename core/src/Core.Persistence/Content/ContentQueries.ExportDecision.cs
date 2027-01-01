namespace Core.Persistence.Content;

/// <summary>The statements of the decision on a request to export, and of the request as it stands for who decides and for who produces.</summary>
public static partial class ContentQueries
{
    /// <summary>A request of the domain declared as it stands.</summary>
    internal const string ReadExportRequest = ReadEveryExportRequest + " WHERE r.id = @id";

    // Each part of the filter counts only when given, and a request that was delivered stands in no other way.
    private const string KeptByTheFilter =
        " WHERE r.requested_at >= coalesce(@start::timestamptz, '-infinity') AND r.requested_at < coalesce(@end::timestamptz, 'infinity') AND (@mark::text IS NULL OR v.mark = @mark) "
        + "AND (@request::bigint IS NULL OR r.id = @request) "
        + "AND (@standing::text IS NULL OR @standing = CASE WHEN v.id IS NOT NULL THEN 'Delivered' WHEN d.id IS NULL THEN 'Waiting' WHEN d.valid_until IS NULL THEN 'Refused' "
        + "WHEN d.valid_until > pg_catalog.clock_timestamp() THEN 'Approved' ELSE 'Expired' END)";

    /// <summary>A page of the requests of the domain declared that the filter keeps, the newest first, each with the production delivered, or the last one, and the delivery.</summary>
    internal const string ReadExportRequests =
        RequestAndDecision
        + "ARRAY(SELECT t.id FROM content.item_text t WHERE t.emptied_at IS NOT NULL AND t.id IN (SELECT NULLIF(pg_catalog.split_part(f.found, ':', 1), '')::bigint "
        + "FROM pg_catalog.unnest(pg_catalog.string_to_array(r.check_findings, ',')) AS f (found))), "
        + "u.id, u.ended_at, u.stopped_at, u.content_digest, u.seal_sequence, v.mark, v.delivered_at, v.archive_digest "
        + "FROM content.export_request r LEFT JOIN content.export_decision d ON d.request_id = r.id LEFT JOIN content.export_delivery v ON v.request_id = r.id "
        + "LEFT JOIN content.export_run u ON u.id = coalesce(v.run_id, (SELECT pg_catalog.max(l.id) FROM content.export_run l WHERE l.request_id = r.id))"
        + KeptByTheFilter + " ORDER BY r.id DESC LIMIT @size OFFSET @skip";

    /// <summary>What the chain keeps of a request of the domain declared, in its order, with the name of who did it: the asking, the decision, each production, each release of a finding and the delivery.</summary>
    internal const string ReadExportEvents =
        "SELECT e.step, p.name, e.occurred_at FROM content.export_request r JOIN public.custody_event e ON e.item_kind = 'export_request' AND e.item_id = r.id "
        + "AND e.step IN ('export_requested', 'export_approved', 'export_refused', 'export_produced', 'export_blocked', 'export_released', 'export_delivered') "
        + "LEFT JOIN public.person p ON p.id = e.actor_person_id WHERE r.id = @id ORDER BY e.sequence";

    /// <summary>How many requests of the domain declared the filter keeps; no row when it keeps none, as with no domain declared.</summary>
    internal const string ReadExportRequestTotal =
        "SELECT pg_catalog.count(*) FROM content.export_request r LEFT JOIN content.export_decision d ON d.request_id = r.id LEFT JOIN content.export_delivery v ON v.request_id = r.id"
        + KeptByTheFilter + " HAVING pg_catalog.count(*) > 0";

    /// <summary>The requests of the domain declared that nobody decided and that the person did not make, the oldest first.</summary>
    internal const string ReadExportRequestsToDecide = ReadEveryExportRequest + " WHERE d.id IS NULL AND r.requested_by <> @person ORDER BY r.id LIMIT @size";

    /// <summary>How many requests of the domain declared wait for the decision of the person; no row when none does.</summary>
    internal const string ReadExportRequestsToDecideTotal =
        "SELECT pg_catalog.count(*) FROM content.export_request r WHERE r.requested_by <> @person "
        + "AND NOT EXISTS (SELECT 1 FROM content.export_decision d WHERE d.request_id = r.id) HAVING pg_catalog.count(*) > 0";

    /// <summary>Who receives the export and the contract, sealed, with the key of the row.</summary>
    internal const string ReadExportParties = "SELECT recipient, contract, dek_epoch, dek_wrapped FROM content.export_request WHERE id = @id";

    /// <summary>Keeps the decision in the name of the person, dated and bounded by the database, which refuses a second one and the one of who asked, and answers what the chain is to say of it.</summary>
    internal const string InsertExportDecision =
        "INSERT INTO content.export_decision AS d (domain_id, request_id, outcome, reason, decided_by) "
        + "VALUES (@domain, @request, @outcome, @reason, @person) RETURNING public.export_decision_reference(d)";

    /// <summary>Every decision of the domain declared, as it is stored, for the copy.</summary>
    internal const string ReadCopyExportDecision = "SELECT pg_catalog.to_jsonb(t)::text FROM content.export_decision t ORDER BY id";

    /// <summary>Every request of the domain declared with nothing that is sealed: its check, which of the items it names were emptied since, what was decided on it, and whether an approval still holds by the clock of the database.</summary>
    internal const string ReadEveryExportRequest =
        RequestAndDecision
        + "ARRAY(SELECT t.id FROM content.item_text t WHERE t.emptied_at IS NOT NULL AND t.id IN (SELECT NULLIF(pg_catalog.split_part(f.found, ':', 1), '')::bigint "
        + "FROM pg_catalog.unnest(pg_catalog.string_to_array(r.check_findings, ',')) AS f (found))) "
        + "FROM content.export_request r LEFT JOIN content.export_decision d ON d.request_id = r.id";

    private const string RequestAndDecision =
        "SELECT r.id, r.campaign_id, r.condition, r.leaves_out, r.selection_digest, r.counts, r.requested_by, r.requested_at, d.reason, d.valid_until, "
        + "coalesce(d.valid_until > pg_catalog.clock_timestamp(), false), d.id IS NOT NULL, r.check_outcome, r.check_findings, ";
}
