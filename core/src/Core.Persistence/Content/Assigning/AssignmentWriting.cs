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

    /// <summary>The name each item of the campaign goes by in its draws.</summary>
    internal static async Task<Dictionary<long, string>> DrawnNamesAsync(CustodyScope scope, Bound[] of, CancellationToken cancellationToken) =>
        (await RowsAsync(scope, ContentQueries.ReadDrawnNames, of, row => (Item: row.GetInt64(0), Name: row.GetString(1)), cancellationToken).ConfigureAwait(false))
            .ToDictionary(item => item.Item, item => item.Name);

    /// <summary>
    /// Assigns the items of the campaign to the person, in the order given and after the ones they have, and then the ones among them that come back, under the seed they were drawn from; the
    /// answer of the chain.
    /// </summary>
    internal static Task<CustodyResult> MakeAsync(
        CustodyScope scope, AssignmentAct act, (long Campaign, string Seed, IReadOnlyList<long> Returning) draw, IReadOnlyList<long> items, CancellationToken cancellationToken)
    {
        Bound[] values =
        [
            new("domain", NpgsqlDbType.Integer, act.DomainId), new("person", NpgsqlDbType.Bigint, act.PersonId), new("by", NpgsqlDbType.Bigint, act.Author.PersonId),
            new("campaign", NpgsqlDbType.Bigint, draw.Campaign), new("seed", NpgsqlDbType.Text, draw.Seed), new("items", IdentifierArray, items.ToArray()),
            new("returning", IdentifierArray, draw.Returning.ToArray()),
        ];
        return AfterItsEventAsync(scope, CustodyEvent.AssignmentMade(act.Author, act.About, act.PersonId), (ContentQueries.InsertAssignments, values), cancellationToken);
    }

    /// <summary>Removes the assignments in force of the person, and never an annotation; the answer of the chain, or null when there was none.</summary>
    internal static async Task<CustodyResult?> RemoveAsync(CustodyScope scope, AssignmentAct act, CancellationToken cancellationToken)
    {
        Bound[] values = [new("person", NpgsqlDbType.Bigint, act.PersonId), new("by", NpgsqlDbType.Bigint, act.Author.PersonId)];
        return await ScalarAsync(scope, (ContentQueries.ReadRemovableAssignments, values), cancellationToken).ConfigureAwait(false) is null
            ? null
            : await AfterItsEventAsync(
                scope, CustodyEvent.AssignmentRemoved(act.Author, act.About, act.PersonId), (ContentQueries.RemoveAssignments, values), cancellationToken).ConfigureAwait(false);
    }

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
