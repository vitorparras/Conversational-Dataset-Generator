using System.Runtime.CompilerServices;
using Core.Persistence.Content;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Chain.Append;
using Npgsql;

namespace Core.Persistence.Ingestion;

/// <summary>
/// The refusal of the review at an item of the sample it cannot go past (issue 946): one without the pseudonymized text, or one withheld, not cleared for the version it holds. The whole
/// batch is rejected with its material, in one transaction, with an event of its own that tells no personal data found. The database refuses each anywhere but at the first such item of
/// the sample, at a place the review reached; the refusal of an item without the text at a withheld item is answered as withheld.
/// </summary>
public sealed class SampleRefusals
{
    /// <summary>The motive with which the refusal at an item without the text rejects the batch, the same in the row and in the chain.</summary>
    internal const string Motive = "sample_item_not_pseudonymized";

    /// <summary>The motive with which the refusal at a withheld item rejects the batch, the same in the row and in the chain.</summary>
    internal const string WithheldMotive = "sample_item_withheld";

    private static readonly Refusing Absent =
        new(CustodyEvent.BatchReviewRefused, ReviewStatements.AbsentFinding, Motive, ContentQueries.CloseBatchReviewAbsent, BatchReviewOutcome.SamplePseudonymized);

    private static readonly Refusing AtWithheld =
        new(CustodyEvent.BatchReviewWithheld, ReviewStatements.WithheldFinding, WithheldMotive, ContentQueries.CloseBatchReviewWithheld, BatchReviewOutcome.NotWithheld);

    private readonly NpgsqlDataSource dataSource;

    /// <summary>Refusals over the database of the application.</summary>
    public SampleRefusals(NpgsqlDataSource dataSource)
    {
        this.dataSource = dataSource;
    }

    /// <summary>The finding the row keeps for the refusal at an item without the text, never one of personal data.</summary>
    public static string Finding => ReviewStatements.AbsentFinding;

    /// <summary>The finding the row keeps for the refusal at a withheld item, never one of personal data.</summary>
    public static string WithheldFinding => ReviewStatements.WithheldFinding;

    /// <summary>Records the review that stopped at the item without the pseudonymized text and rejects the whole batch with it.</summary>
    /// <param name="request">The batch, the reviewer and the place of the item.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    public Task<BatchReviewResult> RefuseAsync(BatchRefusing request, CancellationToken cancellationToken) => StartAsync(request, Absent, cancellationToken);

    /// <summary>Records the review that stopped at the withheld item, without reading it, and rejects the whole batch with it.</summary>
    /// <param name="request">The batch, the reviewer and the place of the item.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    public Task<BatchReviewResult> RefuseWithheldAsync(BatchRefusing request, CancellationToken cancellationToken) => StartAsync(request, AtWithheld, cancellationToken);

    /// <summary>Why the refusal at the place would not be taken, or null when it would, as the confirmation of it asks before any step: it writes nothing and reads no text.</summary>
    /// <param name="request">The batch, the reviewer and the place of the item, one the review reached.</param>
    /// <param name="withheld">True for the refusal at a withheld item, false for the one at an item without the pseudonymized text.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    public Task<BatchReviewOutcome?> BarredAsync(BatchRefusing request, bool withheld, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        Guard(request);
        return BarringAsync(request, withheld, cancellationToken);
    }

    private async Task<BatchReviewOutcome?> BarringAsync(BatchRefusing request, bool withheld, CancellationToken cancellationToken)
    {
        var refusal = withheld ? AtWithheld : Absent;
        var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Person(request.ReviewerId), request.DomainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var scope = transaction.AsCustodyScope();
            return await EarlyAsync(scope, (request, refusal), cancellationToken).ConfigureAwait(false)
                ?? (await FirstAsync(scope, request, withheld, cancellationToken).ConfigureAwait(false) ? null : refusal.Missed);
        }
    }

    /// <summary>Whether the item at the place is the first of the sample that the refusal is about.</summary>
    private static async Task<bool> FirstAsync(CustodyScope scope, BatchRefusing request, bool withheld, CancellationToken cancellationToken) => withheld
        ? await ReviewStatements.ItemWithheldOutcomeAsync(scope, request.BatchId, request.Place, cancellationToken).ConfigureAwait(false) is not null
            && !await ReviewStatements.WithheldAsync(scope, request.BatchId, request.Place - 1, cancellationToken).ConfigureAwait(false)
        : !await ReviewStatements.PseudonymizedAsync(scope, request.BatchId, request.Place, cancellationToken).ConfigureAwait(false)
            && await ReviewStatements.PseudonymizedAsync(scope, request.BatchId, request.Place - 1, cancellationToken).ConfigureAwait(false);

    private static void Guard(BatchRefusing request)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.DomainId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.BatchId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.ReviewerId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.Place);
    }

    private static async Task<CustodyResult> AppendAsync(CustodyScope scope, (BatchRefusing Request, Refusing Refusal) step, CancellationToken cancellationToken)
    {
        var (request, refusal) = step;
        var reviewed = await CustodyAppend.AppendAsync(scope, refusal.Reviewed(request.ReviewerId, request.BatchId), cancellationToken).ConfigureAwait(false);
        return reviewed.Outcome == CustodyOutcome.Appended
            ? await CustodyAppend.AppendAsync(scope, CustodyEvent.BatchRejected(CustodyAuthor.Person(request.ReviewerId), request.BatchId, refusal.KeptMotive), cancellationToken)
                .ConfigureAwait(false)
            : reviewed;
    }

    private static async Task<BatchReviewOutcome?> EarlyAsync(CustodyScope scope, (BatchRefusing Request, Refusing Refusal) step, CancellationToken cancellationToken)
    {
        var (request, refusal) = step;
        await ReviewStatements.DeclareDomainAsync(scope, request.ReviewerId, request.DomainId, cancellationToken).ConfigureAwait(false);
        return BatchReviews.Refusal(await ReviewStatements.HeldAsync(scope, request.BatchId, cancellationToken).ConfigureAwait(false), drawing: false)
            ?? (ReferenceEquals(refusal, Absent) ? await ReviewStatements.ItemWithheldOutcomeAsync(scope, request.BatchId, request.Place, cancellationToken).ConfigureAwait(false) : null);
    }

    private static async Task<CustodyResult?> RefuseInAsync(
        CustodyScope scope, BatchRefusing request, Refusing refusal, StrongBox<BatchReviewOutcome?> early, CancellationToken cancellationToken)
    {
        early.Value = await EarlyAsync(scope, (request, refusal), cancellationToken).ConfigureAwait(false);
        if (early.Value is not null)
        {
            return null;
        }

        var appended = await AppendAsync(scope, (request, refusal), cancellationToken).ConfigureAwait(false);
        if (appended.Outcome != CustodyOutcome.Appended)
        {
            return appended;
        }

        // The statement guards the place and the item itself, so that an item that changes in between writes nothing.
        var rows = await ReviewStatements.ChangeAsync(
            scope, refusal.Statement, cancellationToken, ReviewStatements.Id("id", request.BatchId), ReviewStatements.Id("reviewer", request.ReviewerId),
            new NpgsqlParameter("finding", refusal.KeptFinding), new NpgsqlParameter("motive", refusal.KeptMotive), new NpgsqlParameter("place", request.Place)).ConfigureAwait(false);
        if (rows != 1)
        {
            early.Value = refusal.Missed;
            return null;
        }

        await ReviewStatements.RemoveMaterialAsync(scope, request.BatchId, cancellationToken).ConfigureAwait(false);
        return await CustodyAppend.CommitIfAppendedAsync(scope, appended, cancellationToken).ConfigureAwait(false);
    }

    private Task<BatchReviewResult> StartAsync(BatchRefusing request, Refusing refusal, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        Guard(request);
        return BatchPace.RetriedAsync(() => RefusingAsync((request, refusal), cancellationToken), cancellationToken);
    }

    private async Task<BatchReviewResult> RefusingAsync((BatchRefusing Request, Refusing Refusal) step, CancellationToken cancellationToken)
    {
        var early = new StrongBox<BatchReviewOutcome?>(null);
        var recorded = await CustodyTransaction.RunAsync(
            dataSource, scope => RefuseInAsync(scope, step.Request, step.Refusal, early, cancellationToken), cancellationToken).ConfigureAwait(false);
        return early.Value is { } outcome ? new BatchReviewResult { Outcome = outcome } : BatchReviews.Answered(recorded, BatchReviewOutcome.Rejected, null);
    }

    /// <summary>One refusal: the event of the review, the finding and the motive it keeps, the statement that guards it and the answer when that statement finds no row.</summary>
    private sealed record Refusing(Func<long, long, CustodyEvent> Reviewed, string KeptFinding, string KeptMotive, string Statement, BatchReviewOutcome Missed);
}
