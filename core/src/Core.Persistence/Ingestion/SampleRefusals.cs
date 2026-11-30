using System.Runtime.CompilerServices;
using Core.Persistence.Content;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Chain.Append;
using Npgsql;

namespace Core.Persistence.Ingestion;

/// <summary>
/// The refusal of the review at an item of the sample without the pseudonymized text (issue 946): the review cannot go past it, so the whole batch is rejected with its material, in one
/// transaction, with an event of its own that tells no personal data found. The database refuses it anywhere but at the first item without the text, at a place the review reached.
/// </summary>
public sealed class SampleRefusals
{
    /// <summary>The finding the row keeps for this refusal, never one of personal data.</summary>
    internal const string Finding = ReviewStatements.AbsentFinding;

    /// <summary>The motive with which this refusal rejects the batch, the same in the row and in the chain.</summary>
    internal const string Motive = "sample_item_not_pseudonymized";

    private readonly NpgsqlDataSource dataSource;

    /// <summary>Refusals over the database of the application.</summary>
    public SampleRefusals(NpgsqlDataSource dataSource)
    {
        this.dataSource = dataSource;
    }

    /// <summary>Records the review that stopped at the item without the pseudonymized text and rejects the whole batch with it.</summary>
    /// <param name="request">The batch, the reviewer and the place of the item.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    public Task<BatchReviewResult> RefuseAsync(BatchRefusing request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.DomainId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.BatchId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.ReviewerId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.Place);
        return BatchRetry.RunAsync(() => RefusingAsync(request, cancellationToken), result => result.Collided, BatchRetry.Attempts, cancellationToken);
    }

    private static async Task<CustodyResult> AppendAsync(CustodyScope scope, BatchRefusing request, CancellationToken cancellationToken)
    {
        var reviewed = await CustodyAppend.AppendAsync(scope, CustodyEvent.BatchReviewRefused(request.ReviewerId, request.BatchId), cancellationToken).ConfigureAwait(false);
        return reviewed.Outcome == CustodyOutcome.Appended
            ? await CustodyAppend.AppendAsync(scope, CustodyEvent.BatchRejected(CustodyAuthor.Person(request.ReviewerId), request.BatchId, Motive), cancellationToken).ConfigureAwait(false)
            : reviewed;
    }

    private static async Task<CustodyResult?> RefuseInAsync(CustodyScope scope, BatchRefusing request, StrongBox<BatchReviewOutcome?> early, CancellationToken cancellationToken)
    {
        await ReviewStatements.DeclareDomainAsync(scope, request.DomainId, cancellationToken).ConfigureAwait(false);
        early.Value = BatchReviews.Refusal(await ReviewStatements.HeldAsync(scope, request.BatchId, cancellationToken).ConfigureAwait(false), drawing: false);
        if (early.Value is not null)
        {
            return null;
        }

        var appended = await AppendAsync(scope, request, cancellationToken).ConfigureAwait(false);
        if (appended.Outcome != CustodyOutcome.Appended)
        {
            return appended;
        }

        // The statement guards the place and the text itself, so that an item that gains or loses the text in between writes nothing.
        var rows = await ReviewStatements.ChangeAsync(
            scope, ContentQueries.CloseBatchReviewAbsent, cancellationToken, ReviewStatements.Id("id", request.BatchId), ReviewStatements.Id("reviewer", request.ReviewerId),
            new NpgsqlParameter("finding", Finding), new NpgsqlParameter("motive", Motive), new NpgsqlParameter("place", request.Place)).ConfigureAwait(false);
        if (rows != 1)
        {
            early.Value = BatchReviewOutcome.SamplePseudonymized;
            return null;
        }

        await ReviewStatements.RemoveMaterialAsync(scope, request.BatchId, cancellationToken).ConfigureAwait(false);
        return await CustodyAppend.CommitIfAppendedAsync(scope, appended, cancellationToken).ConfigureAwait(false);
    }

    private async Task<BatchReviewResult> RefusingAsync(BatchRefusing request, CancellationToken cancellationToken)
    {
        var early = new StrongBox<BatchReviewOutcome?>(null);
        var recorded = await CustodyTransaction.RunAsync(dataSource, scope => RefuseInAsync(scope, request, early, cancellationToken), cancellationToken).ConfigureAwait(false);
        return early.Value is { } outcome ? new BatchReviewResult { Outcome = outcome } : BatchReviews.Answered(recorded, BatchReviewOutcome.Rejected, null);
    }
}
