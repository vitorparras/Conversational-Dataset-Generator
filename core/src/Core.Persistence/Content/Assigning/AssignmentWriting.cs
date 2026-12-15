using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Chain.Append;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Assigning;

/// <summary>
/// The writing of an act of assignment in the transaction of the caller, which commits it: the event first, as the database demands, and then the rows. An act with nothing to
/// write leaves no event.
/// </summary>
internal static class AssignmentWriting
{
    internal const NpgsqlDbType IdentifierArray = (NpgsqlDbType)((int)NpgsqlDbType.Array + (int)NpgsqlDbType.Bigint);

    /// <summary>Assigns what the act reaches and the person does not have yet; the answer of the chain, or null when there was nothing to assign.</summary>
    internal static async Task<CustodyResult?> MakeAsync(CustodyScope scope, AssignmentAct act, CancellationToken cancellationToken)
    {
        var items = await RowsAsync(
            scope,
            ContentQueries.ReadAssignableItems,
            [new("person", NpgsqlDbType.Bigint, act.PersonId), new("batch", NpgsqlDbType.Bigint, act.Only(CustodyItemKind.IngestionBatch)), ItemOf(act)],
            row => row.GetInt64(0),
            cancellationToken).ConfigureAwait(false);
        if (items.Count == 0)
        {
            return null;
        }

        Bound[] values =
        [
            new("domain", NpgsqlDbType.Integer, act.DomainId), new("person", NpgsqlDbType.Bigint, act.PersonId), new("by", NpgsqlDbType.Bigint, act.Author.PersonId),
            new("items", IdentifierArray, items.ToArray()),
        ];
        return await AfterItsEventAsync(
            scope, CustodyEvent.AssignmentMade(act.Author, act.About, act.PersonId), (ContentQueries.InsertAssignments, values), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Removes the assignments in force the act reaches, and never an annotation; the answer of the chain, or null when there was none.</summary>
    internal static async Task<CustodyResult?> RemoveAsync(CustodyScope scope, AssignmentAct act, CancellationToken cancellationToken)
    {
        Bound[] values = [new("person", NpgsqlDbType.Bigint, act.PersonId), new("by", NpgsqlDbType.Bigint, act.Author.PersonId), ItemOf(act)];
        return await ScalarAsync(scope, (ContentQueries.ReadAssignmentsInForce, values), cancellationToken).ConfigureAwait(false) is null
            ? null
            : await AfterItsEventAsync(
                scope, CustodyEvent.AssignmentRemoved(act.Author, act.About, act.PersonId), (ContentQueries.RemoveAssignments, values), cancellationToken).ConfigureAwait(false);
    }

    private static Bound ItemOf(AssignmentAct act) => new("item", NpgsqlDbType.Bigint, act.Only(CustodyItemKind.ItemText));

    private static async Task<CustodyResult> AfterItsEventAsync(CustodyScope scope, CustodyEvent pending, (string Statement, Bound[] Values) rows, CancellationToken cancellationToken)
    {
        var appended = await CustodyAppend.AppendAsync(scope, pending, cancellationToken).ConfigureAwait(false);
        if (appended.Outcome == CustodyOutcome.Appended)
        {
            _ = await ScalarAsync(scope, rows, cancellationToken).ConfigureAwait(false);
        }

        return appended;
    }
}
