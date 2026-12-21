using Core.Persistence.Custody.Chain;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content;

/// <summary>
/// The turn a person takes in a domain to record a new text of the curation, until the transaction ends: of the same form sent twice at once, the second sees what the first recorded.
/// The texts are sealed with a key of their own, so the database cannot tell that two rows say the same, and only what is read and opened under the turn can.
/// </summary>
internal static class NewTextTurn
{
    private const string Lock = "SELECT pg_advisory_xact_lock(hashtext('new_curation_text:' || @domain), hashtext(@person::text))";

    /// <summary>Waits for the turn; what is read after it, in a statement of its own, has what the one before committed.</summary>
    internal static Task TakeAsync(CustodyScope scope, int domainId, long personId, CancellationToken cancellationToken) =>
        RowsAsync(scope, Lock, [new("domain", NpgsqlDbType.Integer, domainId), new("person", NpgsqlDbType.Bigint, personId)], _ => true, cancellationToken);
}
