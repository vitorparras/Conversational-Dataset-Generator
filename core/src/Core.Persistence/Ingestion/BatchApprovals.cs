using System.Runtime.CompilerServices;
using Core.Persistence.Content;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Chain.Append;
using Npgsql;

namespace Core.Persistence.Ingestion;

/// <summary>
/// The approval of a batch after its whole sample was reviewed clean (#822): review and acceptance are two events and two row changes in one transaction, with the event of the
/// pseudonymization before the acceptance when some item of the batch is pseudonymized (#102). A sample with an item without the pseudonymized text is not approved, even when every place
/// of it was marked (#939), and the statement of the approval itself refuses it (#946). Nor is a sample approved before every place of it was marked, which the database refuses too.
/// </summary>
public sealed class BatchApprovals
{
    private readonly NpgsqlDataSource dataSource;

    /// <summary>Approvals over the database of the application.</summary>
    public BatchApprovals(NpgsqlDataSource dataSource)
    {
        this.dataSource = dataSource;
    }

    /// <summary>Records the clean review of the whole sample and accepts the batch with it.</summary>
    /// <param name="request">The batch and the person who approves.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    public Task<BatchReviewResult> ApproveAsync(BatchApproval request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.DomainId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.BatchId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.ReviewerId);
        return BatchPace.RetriedAsync(() => ApprovingAsync(request, cancellationToken), cancellationToken);
    }

    private static async Task<CustodyResult> AppendAsync(CustodyScope scope, BatchApproval request, CancellationToken cancellationToken)
    {
        var reviewed = await CustodyAppend.AppendAsync(scope, CustodyEvent.BatchReviewed(request.ReviewerId, request.BatchId, found: false), cancellationToken).ConfigureAwait(false);
        if (reviewed.Outcome != CustodyOutcome.Appended)
        {
            return reviewed;
        }

        var author = CustodyAuthor.Person(request.ReviewerId);
        return await IngestionBatches.AppendPseudonymizedAsync(scope, author, request.BatchId, cancellationToken).ConfigureAwait(false) is { Outcome: not CustodyOutcome.Appended } refused
            ? refused
            : await CustodyAppend.AppendAsync(scope, CustodyEvent.BatchAccepted(author, request.BatchId), cancellationToken).ConfigureAwait(false);
    }

    private static async Task<BatchReviewOutcome?> RefusalAsync(CustodyScope scope, BatchApproval request, CancellationToken cancellationToken)
    {
        await ReviewStatements.DeclareDomainAsync(scope, request.ReviewerId, request.DomainId, cancellationToken).ConfigureAwait(false);
        var held = await ReviewStatements.HeldAsync(scope, request.BatchId, cancellationToken).ConfigureAwait(false);
        return BatchReviews.Refusal(held, drawing: false)
            ?? await ReviewStatements.WithheldOutcomeAsync(scope, request.BatchId, ReviewStatements.WholeSample, cancellationToken).ConfigureAwait(false)
            ?? (held!.ReviewedPosition < held.Sample!.Count ? BatchReviewOutcome.ReviewIncomplete : null);
    }

    private static async Task<BatchReviewOutcome?> CloseAsync(CustodyScope scope, BatchApproval request, CancellationToken cancellationToken)
    {
        var rows = await ReviewStatements.ChangeAsync(
            scope, ContentQueries.CloseBatchApproval, cancellationToken, ReviewStatements.Id("id", request.BatchId), ReviewStatements.Id("reviewer", request.ReviewerId)).ConfigureAwait(false);
        if (rows != 1)
        {
            // The state and the withheld items were asked in this same transaction, so only an item without the text is left to find no row.
            return BatchReviewOutcome.NotPseudonymized;
        }

        try
        {
            await new BatchStateChange(request.BatchId, ReviewStatements.AcceptedState, Motive: null).ChangeAsync(scope, cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (PostgresException repeated) when (repeated.SqlState == PostgresErrorCodes.UniqueViolation && repeated.ConstraintName == IngestionBatches.AcceptedDigestIndex)
        {
            return BatchReviewOutcome.AlreadyReceived;
        }
    }

    private static async Task<CustodyResult?> ApproveInAsync(CustodyScope scope, BatchApproval request, StrongBox<BatchReviewOutcome?> early, CancellationToken cancellationToken)
    {
        early.Value = await RefusalAsync(scope, request, cancellationToken).ConfigureAwait(false);
        if (early.Value is not null)
        {
            return null;
        }

        var appended = await AppendAsync(scope, request, cancellationToken).ConfigureAwait(false);
        if (appended.Outcome != CustodyOutcome.Appended)
        {
            return appended;
        }

        early.Value = await CloseAsync(scope, request, cancellationToken).ConfigureAwait(false);
        if (early.Value is not null)
        {
            return null;
        }

        return await AssignmentRule.OnAcceptedBatchAsync(scope, request.DomainId, request.BatchId, cancellationToken).ConfigureAwait(false)
            ?? await CustodyAppend.CommitIfAppendedAsync(scope, appended, cancellationToken).ConfigureAwait(false);
    }

    private async Task<BatchReviewResult> ApprovingAsync(BatchApproval request, CancellationToken cancellationToken)
    {
        var early = new StrongBox<BatchReviewOutcome?>(null);
        var recorded = await CustodyTransaction.RunAsync(dataSource, scope => ApproveInAsync(scope, request, early, cancellationToken), cancellationToken).ConfigureAwait(false);
        return early.Value is { } outcome ? new BatchReviewResult { Outcome = outcome } : BatchReviews.Answered(recorded, BatchReviewOutcome.Approved, null);
    }
}
