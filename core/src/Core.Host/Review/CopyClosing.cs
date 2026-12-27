using Core.Persistence.Custody;
using Core.Persistence.Ingestion;

namespace Core.Host.Review;

/// <summary>
/// The approval of the batch, with the copy of a file the domain already accepted turned back by the database and then rejected as already received, and the rejection of a batch whose
/// submission was interrupted.
/// </summary>
internal sealed class CopyClosing
{
    private readonly BatchApprovals approvals;
    private readonly IngestionBatches batches;

    internal CopyClosing(BatchApprovals approvals, IngestionBatches batches)
    {
        this.approvals = approvals;
        this.batches = batches;
    }

    internal async Task<BatchReviewOutcome> ApproveAsync(BatchEntry batch, long reviewer, CancellationToken cancellationToken)
    {
        var approved = (await approvals.ApproveAsync(new BatchApproval(batch.DomainId, batch.Id, reviewer), cancellationToken).ConfigureAwait(false)).Outcome;
        if (approved != BatchReviewOutcome.AlreadyReceived)
        {
            return approved;
        }

        return await RejectAsync(batch, reviewer, BatchMotives.AlreadyReceived, cancellationToken).ConfigureAwait(false) == BatchOutcome.Rejected
            ? BatchReviewOutcome.AlreadyReceived
            : BatchReviewOutcome.NotRecorded;
    }

    /// <summary>Rejects, in the name of the person, a batch whose submission was interrupted; whoever calls has made sure that nobody goes on writing it.</summary>
    internal Task<BatchOutcome> RejectInterruptedAsync(BatchEntry batch, long reviewer, CancellationToken cancellationToken) =>
        RejectAsync(batch, reviewer, BatchMotives.SubmissionInterrupted, cancellationToken);

    private async Task<BatchOutcome> RejectAsync(BatchEntry batch, long reviewer, string motive, CancellationToken cancellationToken) =>
        (await batches.RejectAsync(new BatchClosing(batch.DomainId, batch.Id, CustodyAuthor.Person(reviewer)), motive, cancellationToken).ConfigureAwait(false)).Outcome;
}
