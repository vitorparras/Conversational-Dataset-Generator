namespace Core.Persistence.Content;

/// <summary>The statements of the decision on a request to export, and of the request as it stands for who decides and for who produces.</summary>
public static partial class ContentQueries
{
    /// <summary>A request of the domain declared with how its check ended and what was decided on it, and whether an approval still holds by the clock of the database. Nothing sealed is read.</summary>
    internal const string ReadExportRequest =
        "SELECT r.id, r.campaign_id, r.condition, r.leaves_out, r.selection_digest, r.counts, r.requested_by, r.requested_at, d.reason, d.valid_until, "
        + "coalesce(d.valid_until > pg_catalog.clock_timestamp(), false), d.id IS NOT NULL, r.check_outcome "
        + "FROM content.export_request r LEFT JOIN content.export_decision d ON d.request_id = r.id WHERE r.id = @id";

    /// <summary>Who receives the export and the contract, sealed, with the key of the row.</summary>
    internal const string ReadExportParties = "SELECT recipient, contract, dek_epoch, dek_wrapped FROM content.export_request WHERE id = @id";

    /// <summary>Keeps the decision in the name of the person, dated and bounded by the database, which refuses a second one and the one of who asked, and answers what the chain is to say of it.</summary>
    internal const string InsertExportDecision =
        "INSERT INTO content.export_decision AS d (domain_id, request_id, outcome, reason, decided_by) "
        + "VALUES (@domain, @request, @outcome, @reason, @person) RETURNING public.export_decision_reference(d)";

    /// <summary>Every decision of the domain declared, as it is stored, for the copy.</summary>
    internal const string ReadCopyExportDecision = "SELECT pg_catalog.to_jsonb(t)::text FROM content.export_decision t ORDER BY id";
}
