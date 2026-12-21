using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Assigning;

/// <summary>
/// The assignments of the items: whether a person has one, how far it is, and the removal of the ones a grant past its end left. The draw of a campaign, its redistribution and the end of a grant
/// write theirs inside the act that causes them.
/// </summary>
public sealed class Assignments
{
    private readonly NpgsqlDataSource dataSource;

    /// <summary>The assignments over the database.</summary>
    /// <param name="dataSource">The source of the connections, with the application's credential.</param>
    public Assignments(NpgsqlDataSource dataSource)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        this.dataSource = dataSource;
    }

    /// <summary>Removes, by the rule, the assignments that grants past their end left; the refusal that stopped it, for the caller to try again, or null. Nothing depends on the moment
    /// it runs: the end of the grant closes the domain to the person by itself.</summary>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public async Task<CustodyOutcome?> RemoveExpiredAsync(CancellationToken cancellationToken)
    {
        List<long> ended = [];
        _ = await CustodyTransaction.RunAsync(
            dataSource,
            async scope =>
            {
                ended = await RowsAsync(scope, DomainGrantStatements.EndedGrants, [FunctionOf()], row => row.GetInt64(0), cancellationToken).ConfigureAwait(false);
                return null;
            },
            cancellationToken).ConfigureAwait(false);
        foreach (var grant in ended)
        {
            if (await CustodyTransaction.RunAsync(dataSource, scope => AssignmentRule.OnEndedGrantAsync(scope, grant, cancellationToken), cancellationToken).ConfigureAwait(false)
                is { Outcome: not CustodyOutcome.Appended } refused)
            {
                return refused.Outcome;
            }
        }

        return null;
    }

    /// <summary>Whether the item is assigned to the person, already annotated by them or not.</summary>
    /// <param name="domainId">The domain.</param>
    /// <param name="personId">The person, who reads their own.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<bool> IsMineAsync(int domainId, long personId, long itemId, CancellationToken cancellationToken) =>
        (await ReadingAsync(
            ContentActor.Person(personId), domainId, (ContentQueries.ReadAssignmentsInForce, [PersonOf(personId), ItemOf(itemId)]), row => row.GetInt64(0), cancellationToken)
            .ConfigureAwait(false)).Count > 0;

    /// <summary>
    /// Whether every one of the items is of a material the person has at least one item of, so that a block of a material is opened whole or not at all. Which of them is theirs is not told.
    /// </summary>
    /// <param name="domainId">The domain.</param>
    /// <param name="personId">The person, who reads their own.</param>
    /// <param name="items">The items.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<bool> AreReachedAsync(int domainId, long personId, IReadOnlyList<long> items, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(items);
        Bound[] values = [PersonOf(personId), new("items", AssignmentWriting.IdentifierArray, items.ToArray())];
        var reached = await ReadingAsync(
            ContentActor.Person(personId), domainId, (ContentQueries.ReadItemsReached, values), row => row.GetInt64(0), cancellationToken).ConfigureAwait(false);
        return !items.Except(reached).Any();
    }

    /// <summary>How far the item is, for who curates the domain; never for who annotates, who sees only their own part. Null for an item the domain does not hold.</summary>
    /// <param name="domainId">The domain.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<ItemProgressCounts?> ProgressAsync(int domainId, long itemId, CancellationToken cancellationToken) =>
        (await ReadingAsync(
            ContentActor.Of(SystemWork.Assignment),
            domainId,
            (ContentQueries.ReadItemProgress, [ItemOf(itemId), FunctionOf()]),
            row => new ItemProgressCounts(row.GetInt32(0), row.GetInt32(1)),
            cancellationToken).ConfigureAwait(false)).SingleOrDefault();

    /// <summary>The decisions on the items of a material and the ones on it as a whole, counted apart; none for a material the domain does not hold.</summary>
    /// <param name="domainId">The domain.</param>
    /// <param name="batchId">The batch of the material.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<MaterialProgressCounts?> MaterialProgressAsync(int domainId, long batchId, CancellationToken cancellationToken) =>
        (await ReadingAsync(
            ContentActor.Of(SystemWork.Assignment),
            domainId,
            (ContentQueries.ReadMaterialProgress, [new("id", NpgsqlDbType.Bigint, batchId), FunctionOf()]),
            row => new MaterialProgressCounts(row.GetInt32(0), row.GetInt32(1), row.GetInt32(2), row.IsDBNull(3) ? null : row.GetInt32(3)),
            cancellationToken).ConfigureAwait(false)).SingleOrDefault();

    private static Bound PersonOf(long personId) => new("person", NpgsqlDbType.Bigint, personId);

    private static Bound ItemOf(long itemId) => new("item", NpgsqlDbType.Bigint, itemId);

    private static Bound FunctionOf() => new("annotation", NpgsqlDbType.Text, PersonFunctions.Annotation);

    private async Task<List<T>> ReadingAsync<T>(
        ContentActor actor, int domainId, (string Statement, Bound[] Values) query, Func<NpgsqlDataReader, T> read, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, actor, domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            return await RowsAsync(transaction.AsCustodyScope(), query.Statement, query.Values, read, cancellationToken).ConfigureAwait(false);
        }
    }
}
