namespace Core.Persistence.Content;

/// <summary>The statements of the decisions of criterion, whose texts are stored and read sealed.</summary>
public static partial class ContentQueries
{
    /// <summary>Records a decision, in force from the moment the database writes, in the place of the one it names, when it names one.</summary>
    internal const string InsertCriterionDecision =
        "INSERT INTO content.criterion_decision (domain_id, question, decision, rationale, dek_epoch, dek_wrapped, decided_by, replaces) "
        + "VALUES (@domain, @question, @decision, @rationale, @epoch, @wrapped, @person, @replaces) RETURNING id";

    /// <summary>Every decision of the domain declared made until the moment given, or until now, the newest first, with the one it replaced and the one that had replaced it by then.</summary>
    internal const string ReadCriterionDecisions =
        "SELECT c.id, c.decided_at, c.question, c.decision, c.rationale, c.dek_epoch, c.dek_wrapped, p.id, p.decided_at, n.id, n.decided_at FROM content.criterion_decision c "
        + "LEFT JOIN content.criterion_decision p ON p.id = c.replaces "
        + "LEFT JOIN content.criterion_decision n ON n.replaces = c.id AND (@at::timestamptz IS NULL OR n.decided_at <= @at) "
        + "WHERE @at::timestamptz IS NULL OR c.decided_at <= @at ORDER BY c.id DESC";

    /// <summary>The decisions of the person in force in the domain declared, in the columns of <see cref="ReadCriterionDecisions"/>, with none of the ones replaced.</summary>
    internal const string ReadCriterionDecisionsInForceOf =
        "SELECT c.id, c.decided_at, c.question, c.decision, c.rationale, c.dek_epoch, c.dek_wrapped, NULL::bigint, NULL::timestamptz, NULL::bigint, NULL::timestamptz "
        + "FROM content.criterion_decision c WHERE c.decided_by = @person "
        + "AND NOT EXISTS (SELECT 1 FROM content.criterion_decision n WHERE n.replaces = c.id)";

    /// <summary>Every decision of the domain declared, as it is stored, for the copy.</summary>
    internal const string ReadCopyCriterionDecision = "SELECT pg_catalog.to_jsonb(t)::text FROM content.criterion_decision t ORDER BY id";

    /// <summary>The keys of the decisions wrapped under an older epoch, a page at a time.</summary>
    internal const string ReadOlderCriterionKeys = "SELECT id, dek_epoch, dek_wrapped FROM content.criterion_decision WHERE dek_epoch < @newest ORDER BY id LIMIT 500";

    /// <summary>The keys of the decisions after the one given, a batch at a time.</summary>
    internal const string ReadCriterionKeysAfter = "SELECT id, dek_epoch, dek_wrapped FROM content.criterion_decision WHERE id > @after ORDER BY id LIMIT @batch";

    /// <summary>Wraps again the key of a decision; only the wrapped key and its epoch change.</summary>
    internal const string RewrapCriterionKey = "UPDATE content.criterion_decision SET dek_epoch = @epoch, dek_wrapped = @wrapped WHERE id = @id";
}
