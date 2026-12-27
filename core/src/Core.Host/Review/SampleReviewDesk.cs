using System.Globalization;
using Core.Host.Screens;
using Core.Ingestion.Review;
using Core.Persistence.Content;
using Core.Persistence.Ingestion;
using Core.Persistence.People;

namespace Core.Host.Review;

/// <summary>The review of the sample (#610) as the screens ask for it: the domain decides whether a step is allowed before it writes, and the database decides again.</summary>
internal sealed class SampleReviewDesk
{
    private const string Removed = "Pessoa removida";

    private readonly (BatchReviews Reviews, SampleMarks Marks, CopyClosing Closing, SampleRefusals Refusals) steps;
    private readonly (PersonRegistry Registry, Func<CancellationToken, Task<SampleTextAccess>> Texts, int? Declared) around;

    internal SampleReviewDesk(
        BatchReviews reviews,
        SampleMarks marks,
        CopyClosing closing,
        SampleRefusals refusals,
        PersonRegistry registry,
        Func<CancellationToken, Task<SampleTextAccess>> texts,
        int? declared)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(texts);
        steps = (reviews, marks, closing, refusals);
        around = (registry, texts, declared);
    }

    /// <summary>The size the installation declares for the sample; null when it declares none, and then no sample can be drawn.</summary>
    internal int? Declared => around.Declared;

    /// <summary>Draws the sample of the batch for the reviewer, once.</summary>
    internal Task<BatchReviewResult> DrawAsync(BatchEntry batch, long reviewer, CancellationToken cancellationToken) =>
        steps.Reviews.DrawAsync(new BatchSampling(batch.DomainId, batch.Id, reviewer), cancellationToken);

    /// <summary>Marks the item at the place as reviewed, only when it is the next one of the sample; one already marked goes to the database, which answers that it is repeated.</summary>
    internal async Task<BatchReviewOutcome> MarkAsync(BatchEntry batch, (int Place, long Reviewer) marked, CancellationToken cancellationToken) =>
        await TurnedBackAsync(batch, marked.Reviewer, progress => marked.Place >= 1 && marked.Place <= progress.Reviewed ? SampleDecision.Allowed : progress.Mark(marked.Place), cancellationToken).ConfigureAwait(false)
            ?? (await steps.Marks.MarkAsync(new BatchMarking(batch.DomainId, batch.Id, marked.Reviewer, marked.Place), cancellationToken).ConfigureAwait(false)).Outcome;

    /// <summary>Rejects the whole batch for the kind of personal data found at the place, which must be one already marked or the next item of the sample.</summary>
    internal async Task<BatchReviewOutcome> RejectAsync(BatchEntry batch, int place, string kind, long reviewer, CancellationToken cancellationToken) =>
        await TurnedBackAsync(batch, reviewer, progress => progress.Find(place), cancellationToken).ConfigureAwait(false)
            ?? (await steps.Reviews.ReviewAsync(new BatchReviewing(batch.DomainId, batch.Id, reviewer, kind, place), cancellationToken).ConfigureAwait(false)).Outcome;

    /// <summary>Refuses the whole batch at the item without the pseudonymized text at the place, which the database takes only at the first such item of the sample.</summary>
    internal async Task<BatchReviewOutcome> RefuseAsync(BatchEntry batch, (int Place, long Reviewer) refused, CancellationToken cancellationToken) =>
        await TurnedBackAsync(batch, refused.Reviewer, progress => progress.Find(refused.Place), cancellationToken).ConfigureAwait(false)
            ?? (await steps.Refusals.RefuseAsync(new BatchRefusing(batch.DomainId, batch.Id, refused.Reviewer, refused.Place), cancellationToken).ConfigureAwait(false)).Outcome;

    /// <summary>Refuses the whole batch at the withheld item at the place, without reading it, which the database takes only at the first withheld item of the sample.</summary>
    internal async Task<BatchReviewOutcome> RefuseWithheldAsync(BatchEntry batch, (int Place, long Reviewer) refused, CancellationToken cancellationToken) =>
        await TurnedBackAsync(batch, refused.Reviewer, progress => progress.Find(refused.Place), cancellationToken).ConfigureAwait(false)
            ?? (await steps.Refusals.RefuseWithheldAsync(new BatchRefusing(batch.DomainId, batch.Id, refused.Reviewer, refused.Place), cancellationToken).ConfigureAwait(false)).Outcome;

    /// <summary>Why the refusal at the place would go back to the review, or null when its confirmation can be shown: the same answer the refusal gives, with nothing written.</summary>
    internal async Task<BatchReviewOutcome?> BarredAsync(BatchEntry batch, int place, long reviewer, bool withheld, CancellationToken cancellationToken) =>
        await TurnedBackAsync(batch, reviewer, progress => progress.Find(place), cancellationToken).ConfigureAwait(false)
            ?? await steps.Refusals.BarredAsync(new BatchRefusing(batch.DomainId, batch.Id, reviewer, place), withheld, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Approves the batch, only when every item of the sample was reviewed. A copy of a file the domain already accepted is not approved: the database turns the approval back,
    /// and the copy is rejected as already received, so that the batch that holds the file can be shown in its place.
    /// </summary>
    internal async Task<BatchReviewOutcome> ApproveAsync(BatchEntry batch, long reviewer, CancellationToken cancellationToken) =>
        await TurnedBackAsync(batch, reviewer, progress => progress.Approve(), cancellationToken).ConfigureAwait(false)
            ?? await steps.Closing.ApproveAsync(batch, reviewer, cancellationToken).ConfigureAwait(false);

    /// <summary>Rejects a batch whose submission was interrupted, whether its sample was drawn or not.</summary>
    internal Task<BatchOutcome> RejectInterruptedAsync(BatchEntry batch, long reviewer, CancellationToken cancellationToken) =>
        steps.Closing.RejectInterruptedAsync(batch, reviewer, cancellationToken);

    /// <summary>
    /// The sample for the screen: the items with their text, in the order of the draw, and who decided and when once the batch is decided. The outcome says not sampled when no draw was made,
    /// and not recorded when a text could not be read or recorded, in which case nothing of the sample is shown, and whether it was for want of a grant in force.
    /// </summary>
    internal async Task<(BatchReviewOutcome Outcome, SampleReviewScreen.Drawn? Screen, bool WithoutGrant)> ViewAsync(BatchEntry batch, string domain, long reviewer, CancellationToken cancellationToken)
    {
        var held = await steps.Reviews.ReadAsync(ContentActor.Person(reviewer), batch.DomainId, batch.Id, cancellationToken).ConfigureAwait(false);
        if (held?.Sample is null)
        {
            // Whether the batch exists is the rule of the review; that no draw was made is the question of the screen, which shows a closed batch the steps refuse.
            return (BatchReviews.Refusal(held, drawing: false) is BatchReviewOutcome.NotFound ? BatchReviewOutcome.NotFound : BatchReviewOutcome.NotSampled, null, false);
        }

        List<SampleReviewScreen.Item>? items;
        var withoutGrant = false;
        if (held.State == BatchState.Open)
        {
            using var access = await around.Texts(cancellationToken).ConfigureAwait(false);
            (items, withoutGrant) = access.Reader is { } reader
                ? await SampleItems.OpenAsync(reader, batch.Id, batch.DomainId, reviewer, held, cancellationToken).ConfigureAwait(false)
                : (null, false);
        }
        else
        {
            items = SampleItems.Closed(held);
        }

        return items is null
            ? (BatchReviewOutcome.NotRecorded, null, withoutGrant)
            : (BatchReviewOutcome.Drawn, await ScreenAsync(batch.Id, domain, held, items, cancellationToken).ConfigureAwait(false), false);
    }

    private static BatchReviewOutcome Refused(SampleDecision decision) =>
        decision == SampleDecision.ReviewIncomplete ? BatchReviewOutcome.ReviewIncomplete : BatchReviewOutcome.PlaceNotNext;

    private static bool IsRefusal(string finding) => finding == SampleRefusals.Finding || finding == SampleRefusals.WithheldFinding;

    /// <summary>
    /// The outcome that turns a step back before any write: what the state of the batch refuses, by the one rule the database takes (<see cref="BatchReviews.Refusal" />),
    /// or the reason the order of the places refuses it; none when the step may go on.
    /// </summary>
    private async Task<BatchReviewOutcome?> TurnedBackAsync(BatchEntry batch, long reviewer, Func<SampleProgress, SampleDecision> decide, CancellationToken cancellationToken)
    {
        var held = await steps.Reviews.ReadAsync(ContentActor.Person(reviewer), batch.DomainId, batch.Id, cancellationToken).ConfigureAwait(false);
        if (BatchReviews.Refusal(held, drawing: false) is { } refusal)
        {
            return refusal;
        }

        var decision = decide(new SampleProgress(held!.Sample!.Count, held.ReviewedPosition));
        return decision == SampleDecision.Allowed ? null : Refused(decision);
    }

    private async Task<SampleReviewScreen.Drawn> ScreenAsync(
        long batch, string domain, BatchReview held, IReadOnlyList<SampleReviewScreen.Item> items, CancellationToken cancellationToken)
    {
        var names = await around.Registry.NamesOfAsync(held.ReviewerId is { } reviewer ? [reviewer] : [], cancellationToken).ConfigureAwait(false);
        var by = held.ReviewerId is { } id && names.TryGetValue(id, out var name) ? name : Removed;
        var draw = "dos itens " + string.Join(", ", held.Sample!.Select(item => item.ToString(CultureInfo.InvariantCulture)));
        var approval = held.State == BatchState.Accepted && held.ReviewedAt is { } approvedAt ? new SampleReviewScreen.Approval(by, approvedAt, draw) : null;
        var rejection = held.Finding is { } kind && held.ReviewedAt is { } rejectedAt
            ? new SampleReviewScreen.Rejection(by, rejectedAt, held.FindingPosition ?? 0, kind) { Refused = IsRefusal(kind) }
            : null;
        return new SampleReviewScreen.Drawn(batch, domain, around.Declared ?? held.Sample!.Count, items, approval) { Rejected = rejection };
    }
}
