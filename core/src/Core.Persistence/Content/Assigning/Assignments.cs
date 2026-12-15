using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Chain.Append;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Assigning;

/// <summary>
/// The assignments of the items: what a person has to annotate, and the assignment and the removal a person asks for, each written with its event in one serializable
/// transaction, again after a pause while it conflicts with another, up to three times. The assignment by the rule of the domain runs inside the act that causes it.
/// </summary>
public sealed class Assignments
{
    private const int Attempts = 3;
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(200);
    private readonly NpgsqlDataSource dataSource;
    private readonly RetryPlan plan;

    /// <summary>The assignments over the database, pausing on the clock given between two tries.</summary>
    /// <param name="dataSource">The source of the connections, with the application's credential.</param>
    /// <param name="time">The clock on which a write that conflicted pauses before it runs again.</param>
    public Assignments(NpgsqlDataSource dataSource, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(time);
        this.dataSource = dataSource;
        plan = new RetryPlan(Attempts, cancellationToken => Task.Delay(Pause, time, cancellationToken));
    }

    /// <summary>Assigns the item to the person. Whether who asks may assign is for the caller to judge.</summary>
    /// <param name="request">The item, the person and who asks.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public Task<AssignmentResult> AssignAsync(AssignmentRequest request, CancellationToken cancellationToken) => WritingAsync(request, AssignInAsync, cancellationToken);

    /// <summary>Takes the item from the person, and leaves every annotation where it is. Whether who asks may remove is for the caller to judge.</summary>
    /// <param name="request">The item, the person and who asks.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public Task<AssignmentResult> RemoveAsync(AssignmentRequest request, CancellationToken cancellationToken) => WritingAsync(request, RemoveInAsync, cancellationToken);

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

    /// <summary>What the person still has to annotate in the domain, a page at a time.</summary>
    /// <param name="domainId">The domain.</param>
    /// <param name="personId">The person, who reads their own.</param>
    /// <param name="after">The last item of the page before; zero for the first.</param>
    /// <param name="limit">How many items the page holds.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<IReadOnlyList<AssignedItem>> MineAsync(int domainId, long personId, long after, int limit, CancellationToken cancellationToken) =>
        await ReadingAsync(
            ContentActor.Person(personId),
            domainId,
            (ContentQueries.ReadMyAssignments, [PersonOf(personId), new("after", NpgsqlDbType.Bigint, after), new("limit", NpgsqlDbType.Integer, limit)]),
            row => new AssignedItem(row.GetInt64(0), row.IsDBNull(1) ? null : row.GetString(1), row.GetFieldValue<DateTimeOffset>(2)),
            cancellationToken).ConfigureAwait(false);

    /// <summary>Whether the item is assigned to the person, already annotated by them or not.</summary>
    /// <param name="domainId">The domain.</param>
    /// <param name="personId">The person, who reads their own.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<bool> IsMineAsync(int domainId, long personId, long itemId, CancellationToken cancellationToken) =>
        (await ReadingAsync(
            ContentActor.Person(personId), domainId, (ContentQueries.ReadAssignmentsInForce, [PersonOf(personId), ItemOf(itemId)]), row => row.GetInt64(0), cancellationToken)
            .ConfigureAwait(false)).Count > 0;

    /// <summary>Whether every one of the items is assigned to the person, so that a block of a material is opened whole or not at all.</summary>
    /// <param name="domainId">The domain.</param>
    /// <param name="personId">The person, who reads their own.</param>
    /// <param name="items">The items.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<bool> AreMineAsync(int domainId, long personId, IReadOnlyList<long> items, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(items);
        Bound[] values = [PersonOf(personId), new("items", AssignmentWriting.IdentifierArray, items.ToArray())];
        var mine = await ReadingAsync(
            ContentActor.Person(personId), domainId, (ContentQueries.ReadAssignedAmong, values), row => row.GetInt64(0), cancellationToken).ConfigureAwait(false);
        return !items.Except(mine).Any();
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
            (ContentQueries.ReadMaterialProgress, [new("batch", NpgsqlDbType.Bigint, batchId), FunctionOf()]),
            row => new MaterialProgressCounts(row.GetInt32(0), row.GetInt32(1), row.GetInt32(2), row.IsDBNull(3) ? null : row.GetInt32(3)),
            cancellationToken).ConfigureAwait(false)).SingleOrDefault();

    private Task<AssignmentResult> WritingAsync(
        AssignmentRequest request, Func<CustodyScope, AssignmentRequest, CancellationToken, Task<AssignmentResult>> write, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ConflictRetry.RunAsync(() => OnceAsync(request, write, cancellationToken), result => result.Refusal?.Outcome == CustodyOutcome.Conflict, plan, cancellationToken);
    }

    private async Task<AssignmentResult> OnceAsync(
        AssignmentRequest request, Func<CustodyScope, AssignmentRequest, CancellationToken, Task<AssignmentResult>> write, CancellationToken cancellationToken)
    {
        AssignmentResult? result = null;
        try
        {
            var chain = await CustodyTransaction.RunAsync(
                dataSource,
                async scope =>
                {
                    await ContentTransaction.DeclareInScopeAsync(scope, ContentActor.Person(request.ById), request.DomainId, cancellationToken).ConfigureAwait(false);
                    result = await write(scope, request, cancellationToken).ConfigureAwait(false);
                    if (result.Refusal is null)
                    {
                        await scope.CommitAsync(cancellationToken).ConfigureAwait(false);
                    }

                    return result.Refusal;
                },
                cancellationToken).ConfigureAwait(false);
            return chain is null ? result! : new AssignmentResult(AssignmentOutcome.NotRecorded) { Refusal = chain };
        }
        catch (PostgresException failed) when (failed.SqlState == CustodyStatements.ChainBrokenSqlState)
        {
            return new AssignmentResult(AssignmentOutcome.NotRecorded) { Refusal = CustodyRefusals.ChainBroken() };
        }
    }

    private static async Task<AssignmentResult> AssignInAsync(CustodyScope scope, AssignmentRequest request, CancellationToken cancellationToken)
    {
        var annotates = await ScalarAsync(
            scope, (ContentQueries.ReadAssigneeOfItem, [PersonOf(request.PersonId), ItemOf(request.ItemId), FunctionOf()]), cancellationToken).ConfigureAwait(false);
        if (annotates is null)
        {
            return new AssignmentResult(AssignmentOutcome.ItemNotFound);
        }

        if (annotates is false)
        {
            var refused = CustodyEvent.AssignmentRefused(CustodyAuthor.Person(request.ById), request.ItemId, request.PersonId);
            return Answered(await CustodyAppend.AppendAsync(scope, refused, cancellationToken).ConfigureAwait(false), AssignmentOutcome.WithoutGrant);
        }

        var made = await AssignmentWriting.MakeAsync(scope, ActOf(request), cancellationToken).ConfigureAwait(false);
        return made is null ? new AssignmentResult(AssignmentOutcome.AlreadyAssigned) : Answered(made, AssignmentOutcome.Assigned);
    }

    private static async Task<AssignmentResult> RemoveInAsync(CustodyScope scope, AssignmentRequest request, CancellationToken cancellationToken)
    {
        var removed = await AssignmentWriting.RemoveAsync(scope, ActOf(request), cancellationToken).ConfigureAwait(false);
        return removed is null ? new AssignmentResult(AssignmentOutcome.NotAssigned) : Answered(removed, AssignmentOutcome.Removed);
    }

    private static AssignmentResult Answered(CustodyResult chain, AssignmentOutcome done) =>
        chain.Outcome == CustodyOutcome.Appended ? new AssignmentResult(done) : new AssignmentResult(AssignmentOutcome.NotRecorded) { Refusal = chain };

    private static AssignmentAct ActOf(AssignmentRequest request) =>
        new(CustodyAuthor.Person(request.ById), new CustodyItem(CustodyItemKind.ItemText, request.ItemId), request.DomainId, request.PersonId);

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
