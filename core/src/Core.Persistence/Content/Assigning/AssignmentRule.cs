using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Chain.Append;
using Core.Persistence.Domains;
using Core.Persistence.People;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Assigning;

/// <summary>
/// The rule of the grant: who stops annotating in the domain loses the assignments in force there, and who starts gets none, since only the opening of a campaign gives them. It runs last in the transaction of the act that calls it, as the system, and leaves that actor declared; the answer is the refusal of the chain, which refuses the
/// whole act, or null.
/// </summary>
internal static class AssignmentRule
{
    /// <summary>
    /// Brings the assignments of the person to the grant just written or revoked: who still annotates in the domain keeps them, and who does not loses the ones in force. The answer of the chain, or null when there was nothing to write.
    /// </summary>
    internal static async Task<CustodyResult?> OnGrantAsync(CustodyScope scope, long grantId, CancellationToken cancellationToken)
    {
        var (person, domain, annotates) = (await RowsAsync(
            scope,
            DomainGrantStatements.HolderNow,
            [new("grant", NpgsqlDbType.Bigint, grantId), new("function", NpgsqlDbType.Text, PersonFunctions.Annotation)],
            row => (row.GetInt64(0), row.GetInt32(1), row.GetBoolean(2)),
            cancellationToken).ConfigureAwait(false))[0];
        if (annotates)
        {
            return null;
        }

        await ContentTransaction.DeclareInScopeAsync(scope, ContentActor.Of(SystemWork.Assignment), domain, cancellationToken).ConfigureAwait(false);
        var act = new AssignmentAct(CustodyAuthor.System, new CustodyItem(CustodyItemKind.DomainGrant, grantId), domain, person);
        return await AssignmentWriting.RemoveAsync(scope, act, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Does the same, in a transaction of its own, for a grant past its end.</summary>
    internal static async Task<CustodyResult?> OnEndedGrantAsync(CustodyScope scope, long grantId, CancellationToken cancellationToken) =>
        await OnGrantAsync(scope, grantId, cancellationToken).ConfigureAwait(false) is { } written
            ? await CustodyAppend.CommitIfAppendedAsync(scope, written, cancellationToken).ConfigureAwait(false)
            : null;
}
