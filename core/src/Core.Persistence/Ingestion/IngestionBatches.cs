using System.Globalization;
using System.Runtime.CompilerServices;
using Core.Persistence.Content;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Chain.Append;
using Npgsql;

namespace Core.Persistence.Ingestion;

/// <summary>
/// The batch of ingestion: the unit in which material comes in and goes out. It opens with no content (no signature here takes a byte), takes content while it is open,
/// and closes once, accepted or rejected. The opening and the closing are each written with the event of the chain in one serializable transaction, and the database
/// refuses either without its event; a rejection removes the content of the batch in that same transaction, so that no partial material stays reachable.
/// What the batch holds is not readable as stock until it is accepted: the database sees to that, not this class.
/// A write that the chain refuses for a collision with another writer is made again (see <see cref="RetryPlan.OfTheChain" />); the result of the last one is the answer.
/// </summary>
public sealed partial class IngestionBatches
{
    private const string Registered =
        "SELECT EXISTS (SELECT 1 FROM public.person WHERE id = @author), EXISTS (SELECT 1 FROM public.domain WHERE id = @domain), public.declared_domain() IS NOT NULL";
    internal const string AcceptedDigestIndex = "ingestion_batch_accepted_digest";

    private readonly NpgsqlDataSource dataSource;
    private readonly OriginConditions conditions;
    private readonly RetryPlan plan;

    /// <summary>The batches are written through the data source built with the application's credential, and open under one of the conditions the installation knows.</summary>
    /// <param name="dataSource">The application's data source.</param>
    /// <param name="conditions">The conditions the installation knows, the most restrictive first.</param>
    public IngestionBatches(NpgsqlDataSource dataSource, OriginConditions conditions)
        : this(dataSource, conditions, RetryPlan.ChainAttempts)
    {
    }

    /// <summary>The batches as above, and a write that collides is made again until <paramref name="attempts" /> attempts have been made in all.</summary>
    /// <param name="dataSource">The application's data source.</param>
    /// <param name="conditions">The conditions the installation knows, the most restrictive first.</param>
    /// <param name="attempts">The attempts in all, the first included: at least one.</param>
    public IngestionBatches(NpgsqlDataSource dataSource, OriginConditions conditions, int attempts)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(conditions);
        ArgumentOutOfRangeException.ThrowIfLessThan(attempts, 1);
        this.dataSource = dataSource;
        this.conditions = conditions;
        plan = RetryPlan.OfTheChain(attempts: attempts);
    }

    /// <summary>
    /// Opens a batch in the domain, with no content, by a person who must be active; the event of the opening is written with it.
    /// The batch takes the condition the opening declares, which must be one the installation
    /// knows; when it declares none, the batch takes the most restrictive one, and never the most permissive.
    /// A condition the installation does not know refuses the opening, and the result says the value found and the ones accepted.
    /// A batch opened with a motive to be rejected is opened and rejected in one transaction, with the two events of the chain, and the result says it was rejected.
    /// </summary>
    /// <param name="opening">The domain, the person and the condition, if declared.</param>
    /// <param name="cancellationToken">Cancels the opening.</param>
    public Task<BatchResult> OpenAsync(BatchOpening opening, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(opening);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(opening.DomainId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(opening.AuthorId);
        if (opening.RejectedFor is { } motive && !CustodyEvent.IsBatchMotive(motive))
        {
            return Task.FromResult(new BatchResult { Outcome = BatchOutcome.MotiveRefused });
        }

        return opening.Condition is { } declared && conditions.RankOf(declared) < 0
            ? Task.FromResult(new BatchResult { Outcome = BatchOutcome.ConditionUnknown, ConditionFound = declared, ConditionsAccepted = conditions.Names })
            : OpeningAsync(opening with { Condition = opening.Condition ?? conditions.MostRestrictive }, cancellationToken);
    }

    /// <summary>Accepts an open batch: what it holds becomes stock, and the event of the closing is written with it.</summary>
    /// <param name="closing">The batch, its domain and who accepts it.</param>
    /// <param name="cancellationToken">Cancels the closing.</param>
    public Task<BatchResult> AcceptAsync(BatchClosing closing, CancellationToken cancellationToken)
    {
        Check(closing);
        return ClosingAsync(new Closing(closing, CustodyEvent.BatchAccepted(closing.Author, closing.BatchId), "accepted", null), cancellationToken);
    }

    /// <summary>Rejects an open batch: its content is removed in the same transaction, and the batch stays with its motive and the two events of the chain.</summary>
    /// <param name="closing">The batch, its domain and who rejects it.</param>
    /// <param name="motive">Why, as a name of lowercase letters, digits and underscores; never free text.</param>
    /// <param name="cancellationToken">Cancels the closing.</param>
    public Task<BatchResult> RejectAsync(BatchClosing closing, string motive, CancellationToken cancellationToken)
    {
        Check(closing);
        return CustodyEvent.IsBatchMotive(motive)
            ? ClosingAsync(new Closing(closing, CustodyEvent.BatchRejected(closing.Author, closing.BatchId, motive), "rejected", motive), cancellationToken)
            : Task.FromResult(new BatchResult { Outcome = BatchOutcome.MotiveRefused });
    }

    /// <summary>The batch as the database holds it in the domain, whatever its state; null when the domain holds no such batch.</summary>
    /// <param name="actor">Who reads it.</param>
    /// <param name="domainId">The domain of the batch.</param>
    /// <param name="batchId">The batch.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public Task<IngestionBatch?> ReadAsync(ContentActor actor, int domainId, long batchId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(domainId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchId);
        return ReadingAsync(actor, domainId, batchId, cancellationToken);
    }

    /// <summary>
    /// Records in the chain that the items of an open batch were sanitized under a version of the list of steps, which ends its submission; nothing of the batch itself changes.
    /// A batch that is no longer open takes no event, and the answer is null.
    /// </summary>
    /// <param name="batch">The batch, its domain and who submitted the items.</param>
    /// <param name="version">The version of the list of steps the items hold.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public Task<CustodyResult?> SanitizedAsync(BatchClosing batch, string version, CancellationToken cancellationToken)
    {
        Check(batch);
        var sanitized = CustodyEvent.BatchSanitized(batch.Author, batch.BatchId, version);
        return ConflictRetry.RunAsync(
            () => CustodyTransaction.RunAsync(dataSource, scope => SanitizedInAsync(scope, batch, sanitized, cancellationToken), cancellationToken),
            result => result?.Outcome == CustodyOutcome.Conflict, plan, cancellationToken);
    }

    private static async Task<CustodyResult?> SanitizedInAsync(CustodyScope scope, BatchClosing batch, CustodyEvent sanitized, CancellationToken cancellationToken)
    {
        await ContentTransaction.DeclareInScopeAsync(scope, batch.Actor, batch.DomainId, cancellationToken).ConfigureAwait(false);

        // A closing that commits after this reading takes the link of the chain first, so the event collides and the next attempt reads the batch closed.
        if (await BatchStateReading.ReadAsync(scope, batch.BatchId, cancellationToken).ConfigureAwait(false) is not { State: BatchState.Open })
        {
            return null;
        }

        var appended = await CustodyAppend.AppendAsync(scope, sanitized, cancellationToken).ConfigureAwait(false);
        return await CustodyAppend.CommitIfAppendedAsync(scope, appended, cancellationToken).ConfigureAwait(false);
    }

    private static void Check(BatchClosing closing)
    {
        ArgumentNullException.ThrowIfNull(closing);
        ArgumentNullException.ThrowIfNull(closing.Author);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(closing.DomainId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(closing.BatchId);
        if (closing.Author.PersonId is null && closing.Submitter is null && closing.ActingFor is null)
        {
            throw new ArgumentException("A closing by the system names the person whose submission it is.", nameof(closing));
        }
    }

    private static BatchResult Answered(CustodyResult? recorded, BatchOutcome done, long batchId) =>
        recorded?.Outcome == CustodyOutcome.Appended
            ? new BatchResult { Outcome = done, BatchId = batchId, Sequence = recorded.Sequence }
            : new BatchResult { Outcome = BatchOutcome.NotRecorded, Refusal = recorded };

    private Task<BatchResult> OpeningAsync(BatchOpening opening, CancellationToken cancellationToken) =>
        ConflictRetry.RunAsync(() => OpenOnceAsync(opening, cancellationToken), result => result.Collided, plan, cancellationToken);

    private async Task<BatchResult> OpenOnceAsync(BatchOpening opening, CancellationToken cancellationToken)
    {
        var run = new StrongBox<(long Batch, BatchOutcome? Failure)>();
        var recorded = await CustodyTransaction.RunAsync(dataSource, scope => OpenInAsync(scope, opening, run, cancellationToken), cancellationToken).ConfigureAwait(false);
        var done = opening.RejectedFor is null ? BatchOutcome.Opened : BatchOutcome.Rejected;
        return run.Value.Failure is { } outcome ? new BatchResult { Outcome = outcome } : Answered(recorded, done, run.Value.Batch);
    }

    private static async Task<CustodyResult?> OpenInAsync(
        CustodyScope scope, BatchOpening opening, StrongBox<(long Batch, BatchOutcome? Failure)> run, CancellationToken cancellationToken)
    {
        await ContentTransaction.DeclareInScopeAsync(scope, opening.Actor ?? ContentActor.Person(opening.AuthorId), opening.DomainId, cancellationToken).ConfigureAwait(false);
        if (await RefusedBeforeTheRowAsync(scope, opening, cancellationToken).ConfigureAwait(false) is { } unknown)
        {
            run.Value = (0, unknown);
            return null;
        }

        run.Value = (await BatchInsertion.InsertAsync(scope, opening, cancellationToken).ConfigureAwait(false), null);
        var appended = await CustodyAppend.AppendAsync(scope, CustodyEvent.BatchOpened(opening.AuthorId, run.Value.Batch), cancellationToken).ConfigureAwait(false);
        if (appended.Outcome == CustodyOutcome.Appended && opening.RejectedFor is { } motive)
        {
            var batch = run.Value.Batch;
            var rejection = new Closing(new BatchClosing(opening.DomainId, batch, CustodyAuthor.System), CustodyEvent.BatchRejected(CustodyAuthor.System, batch, motive), "rejected", motive);
            appended = await RejectInAsync(scope, rejection, cancellationToken).ConfigureAwait(false);
        }

        return await CustodyAppend.CommitIfAppendedAsync(scope, appended, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The refusal of the row read before it, since the policy of the batch would refuse it first, with no outcome of its own: the person or the domain not registered, or the domain
    /// the database does not give to the actor declared (#115); none when the row may be written.
    /// </summary>
    private static async Task<BatchOutcome?> RefusedBeforeTheRowAsync(CustodyScope scope, BatchOpening opening, CancellationToken cancellationToken)
    {
        var command = scope.CreateCommand(Registered);
        await using (command.ConfigureAwait(false))
        {
            _ = command.Parameters.Add(new NpgsqlParameter("author", NpgsqlTypes.NpgsqlDbType.Bigint) { Value = opening.AuthorId });
            _ = command.Parameters.Add(new NpgsqlParameter("domain", NpgsqlTypes.NpgsqlDbType.Integer) { Value = opening.DomainId });
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                _ = await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
                if (!reader.GetBoolean(0))
                {
                    return BatchOutcome.AuthorUnknown;
                }

                if (!reader.GetBoolean(1))
                {
                    return BatchOutcome.DomainUnknown;
                }

                return reader.GetBoolean(2) ? null : BatchOutcome.WithoutGrant;
            }
        }
    }

    private static async Task<CustodyResult> RejectInAsync(CustodyScope scope, Closing rejection, CancellationToken cancellationToken)
    {
        var appended = await CustodyAppend.AppendAsync(scope, rejection.Event, cancellationToken).ConfigureAwait(false);
        if (appended.Outcome == CustodyOutcome.Appended)
        {
            await new BatchStateChange(rejection.Request.BatchId, rejection.State, rejection.Motive).ChangeAsync(scope, cancellationToken).ConfigureAwait(false);
        }

        return appended;
    }

    private Task<BatchResult> ClosingAsync(Closing closing, CancellationToken cancellationToken) =>
        ConflictRetry.RunAsync(() => CloseOnceAsync(closing, cancellationToken), result => result.Collided, plan, cancellationToken);

    private async Task<BatchResult> CloseOnceAsync(Closing closing, CancellationToken cancellationToken)
    {
        var early = new StrongBox<BatchOutcome?>(null);
        var recorded = await CustodyTransaction.RunAsync(dataSource, scope => CloseInAsync(scope, closing, early, cancellationToken), cancellationToken).ConfigureAwait(false);
        var done = closing.State == "accepted" ? BatchOutcome.Accepted : BatchOutcome.Rejected;
        return early.Value is { } outcome ? new BatchResult { Outcome = outcome } : Answered(recorded, done, closing.Request.BatchId);
    }

    /// <summary>The state is looked at first, so that a batch that does not exist or is closed leaves no event; the event comes before the change, which the database refuses without it.</summary>
    private static async Task<CustodyResult?> CloseInAsync(CustodyScope scope, Closing closing, StrongBox<BatchOutcome?> early, CancellationToken cancellationToken)
    {
        await ContentTransaction.DeclareInScopeAsync(scope, closing.Request.Actor, closing.Request.DomainId, cancellationToken).ConfigureAwait(false);
        if (await BatchStateReading.ClosingRefusalAsync(scope, closing.Request.BatchId, closing.State, closing.Motive, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            early.Value = refused;
            return null;
        }

        var appended = await AppendClosingAsync(scope, closing, cancellationToken).ConfigureAwait(false);
        if (appended.Outcome != CustodyOutcome.Appended)
        {
            return appended;
        }

        try
        {
            await new BatchStateChange(closing.Request.BatchId, closing.State, closing.Motive).ChangeAsync(scope, cancellationToken).ConfigureAwait(false);
        }
        catch (PostgresException repeated) when (repeated.SqlState == PostgresErrorCodes.UniqueViolation && repeated.ConstraintName == AcceptedDigestIndex)
        {
            early.Value = BatchOutcome.AlreadyReceived;
            return null;
        }

        return await CustodyAppend.CommitIfAppendedAsync(scope, appended, cancellationToken).ConfigureAwait(false);
    }

    private async Task<IngestionBatch?> ReadingAsync(ContentActor actor, int domainId, long batchId, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, actor, domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            return await BatchStateReading.ReadAsync(transaction.AsCustodyScope(), batchId, cancellationToken).ConfigureAwait(false);
        }
    }

    private sealed record Closing(BatchClosing Request, CustodyEvent Event, string State, string? Motive);
}
