using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Chain.Append;
using Core.Persistence.Domains;
using Core.Persistence.People;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Assigning;

/// <summary>
/// The rule of the domain: every accepted item is assigned to every person who annotates there, when the batch is accepted and when the grant is written, and the end of the grant
/// removes them. It runs last in the transaction of the act that calls it, as the system, and leaves that actor declared; the answer is the refusal of the chain, which refuses the
/// whole act, or null.
/// </summary>
internal static class AssignmentRule
{
    /// <summary>Assigns the items of the batch just accepted to whoever annotates in the domain.</summary>
    internal static async Task<CustodyResult?> OnAcceptedBatchAsync(CustodyScope scope, int domainId, long batchId, CancellationToken cancellationToken)
    {
        await DeclareAsync(scope, domainId, cancellationToken).ConfigureAwait(false);
        var people = await RowsAsync(
            scope,
            DomainGrantStatements.HoldersOfFunction,
            [new("domain", NpgsqlDbType.Integer, domainId), new("function", NpgsqlDbType.Text, PersonFunctions.Annotation)],
            row => row.GetInt64(0),
            cancellationToken).ConfigureAwait(false);
        foreach (var person in people)
        {
            var act = new AssignmentAct(CustodyAuthor.System, new CustodyItem(CustodyItemKind.IngestionBatch, batchId), domainId, person);
            if (await AssignmentWriting.MakeAsync(scope, act, cancellationToken).ConfigureAwait(false) is { Outcome: not CustodyOutcome.Appended } refused)
            {
                return refused;
            }
        }

        return null;
    }

    /// <summary>
    /// Brings the assignments of the person to the grant just written or revoked: who annotates in the domain now gets every accepted item they do not have, and who does not loses
    /// the ones in force. The answer of the chain, or null when there was nothing to write.
    /// </summary>
    internal static async Task<CustodyResult?> OnGrantAsync(CustodyScope scope, long grantId, CancellationToken cancellationToken)
    {
        var (person, domain, annotates) = (await RowsAsync(
            scope,
            DomainGrantStatements.HolderNow,
            [new("grant", NpgsqlDbType.Bigint, grantId), new("function", NpgsqlDbType.Text, PersonFunctions.Annotation)],
            row => (row.GetInt64(0), row.GetInt32(1), row.GetBoolean(2)),
            cancellationToken).ConfigureAwait(false))[0];
        await DeclareAsync(scope, domain, cancellationToken).ConfigureAwait(false);
        var act = new AssignmentAct(CustodyAuthor.System, new CustodyItem(CustodyItemKind.DomainGrant, grantId), domain, person);
        return annotates
            ? await AssignmentWriting.MakeAsync(scope, act, cancellationToken).ConfigureAwait(false)
            : await AssignmentWriting.RemoveAsync(scope, act, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Does the same, in a transaction of its own, for a grant past its end.</summary>
    internal static async Task<CustodyResult?> OnEndedGrantAsync(CustodyScope scope, long grantId, CancellationToken cancellationToken) =>
        await OnGrantAsync(scope, grantId, cancellationToken).ConfigureAwait(false) is { } written
            ? await CustodyAppend.CommitIfAppendedAsync(scope, written, cancellationToken).ConfigureAwait(false)
            : null;

    private static Task DeclareAsync(CustodyScope scope, int domainId, CancellationToken cancellationToken) =>
        ContentTransaction.DeclareInScopeAsync(scope, ContentActor.Of(SystemWork.Assignment), domainId, cancellationToken);
}
