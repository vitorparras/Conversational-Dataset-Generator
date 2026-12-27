using System.Collections.Frozen;
using Core.Host.Screens;
using Core.Host.Submissions;
using Core.Persistence.Content;
using Core.Persistence.Ingestion;
using Core.Persistence.People;
using Microsoft.AspNetCore.Http.HttpResults;
using Npgsql;

namespace Core.Host.Endpoints;

/// <summary>
/// The routes of the review of the sample (#610), for the curation, none in the menu: draw, review item by item, finding that rejects the batch, refusal at an item without the
/// pseudonymized text (#946) or at a withheld item, approval, and the rejection of a batch whose submission was interrupted.
/// </summary>
internal static class SampleReviewEndpoint
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        var access = ScreenAccess.Unlisted(PersonFunctions.Curation);
        _ = endpoints.MapPost(ScreenPaths.BatchDraw, DrawAsync).WithMetadata(access);
        _ = endpoints.MapPost(ScreenPaths.BatchInterrupted, InterruptedAsync).WithMetadata(access);
        _ = endpoints.MapGet(ScreenPaths.BatchReview, ReviewAsync).WithMetadata(access);
        _ = endpoints.MapPost(ScreenPaths.BatchReviewMark, MarkAsync).WithMetadata(access);
        _ = endpoints.MapPost(ScreenPaths.BatchReviewApprove, ApproveAsync).WithMetadata(access);
        _ = endpoints.MapGet(ScreenPaths.BatchReviewFinding, FindingAsync).WithMetadata(access);
        _ = endpoints.MapPost(ScreenPaths.BatchReviewFinding, RejectAsync).WithMetadata(access);
        _ = endpoints.MapGet(ScreenPaths.BatchReviewRefusal, RefusalAsync).WithMetadata(access);
        _ = endpoints.MapPost(ScreenPaths.BatchReviewRefusal, RefuseAsync).WithMetadata(access);
        _ = endpoints.MapGet(ScreenPaths.BatchReviewWithheld, WithheldAsync).WithMetadata(access);
        _ = endpoints.MapPost(ScreenPaths.BatchReviewWithheld, RefuseWithheldAsync).WithMetadata(access);
    }

    /// <summary>Every outcome of a step goes back to the review with the mark of what became of it in the address; an outcome this does not know is a defect, not a page.</summary>
    private static IResult Answered(HttpContext context, long id, BatchReviewOutcome outcome)
    {
        if (outcome is BatchReviewOutcome.NotRecorded or BatchReviewOutcome.NotFound)
        {
            return outcome == BatchReviewOutcome.NotFound ? ScreenResult.NotFound(context) : ScreenResult.Unavailable(context);
        }

        return Back(context, id, Marks[outcome]);
    }

    /// <summary>The mark of each outcome that goes back to the review; one missing from here is a defect that fails at once, not a page that says nothing.</summary>
    private static readonly FrozenDictionary<BatchReviewOutcome, string> Marks = new Dictionary<BatchReviewOutcome, string>
    {
        [BatchReviewOutcome.Drawn] = SampleReviewScreen.DrawnMark,
        [BatchReviewOutcome.Marked] = SampleReviewScreen.MarkedMark,
        [BatchReviewOutcome.Reviewed] = SampleReviewScreen.MarkedMark,
        [BatchReviewOutcome.Approved] = SampleReviewScreen.ApprovedMark,
        [BatchReviewOutcome.AlreadyReceived] = SampleReviewScreen.ApprovedMark,
        [BatchReviewOutcome.Rejected] = SampleReviewScreen.RejectedMark,
        [BatchReviewOutcome.AlreadySampled] = SampleReviewScreen.RepeatedMark,
        [BatchReviewOutcome.AlreadyMarked] = SampleReviewScreen.RepeatedMark,
        [BatchReviewOutcome.AlreadyReviewed] = SampleReviewScreen.RepeatedMark,
        [BatchReviewOutcome.NotOpen] = SampleReviewScreen.RefusedMark,
        [BatchReviewOutcome.Unfinished] = SampleReviewScreen.RefusedMark,
        [BatchReviewOutcome.NotSampled] = SampleReviewScreen.RefusedMark,
        [BatchReviewOutcome.SizeNotDeclared] = SampleReviewScreen.RefusedMark,
        [BatchReviewOutcome.FindingRefused] = SampleReviewScreen.RefusedMark,
        [BatchReviewOutcome.PlaceNotNext] = SampleReviewScreen.RefusedMark,
        [BatchReviewOutcome.ReviewIncomplete] = SampleReviewScreen.RefusedMark,
        [BatchReviewOutcome.NotPseudonymized] = SampleReviewScreen.NoTextMark,
        [BatchReviewOutcome.SamplePseudonymized] = SampleReviewScreen.RefusedMark,
        [BatchReviewOutcome.Withheld] = SampleReviewScreen.WithheldMark,
        [BatchReviewOutcome.NotWithheld] = SampleReviewScreen.RefusedMark,
    }.ToFrozenDictionary();

    private static IResult Back(HttpContext context, long id, string mark) => PageRedirect.Of(context, $"{ScreenPaths.BatchReviewOf(id)}?{SampleReviewScreen.ResultKey}={mark}");

    private static Task<IResult> DrawAsync(HttpContext context, long id, [AsParameters] SampleReviewSources sources) =>
        GuardedAsync(context, (id, sources), async (found, reviewer) =>
            Answered(context, id, (await sources.Desk!.DrawAsync(found.Batch, reviewer, context.RequestAborted).ConfigureAwait(false)).Outcome));

    /// <summary>Only an interrupted batch is rejected here: one still being written, or closed meanwhile, is left as it is, and the person sees what it is.</summary>
    private static Task<IResult> InterruptedAsync(HttpContext context, long id, [AsParameters] SampleReviewSources sources) =>
        GuardedAsync(context, (id, sources), async (found, reviewer) =>
            found.Standing == SubmissionStanding.Interrupted
            && await sources.Desk!.RejectInterruptedAsync(found.Batch, reviewer, context.RequestAborted).ConfigureAwait(false) is not (BatchOutcome.Rejected or BatchOutcome.AlreadyClosed or BatchOutcome.SubmissionEnded)
                ? ScreenResult.Unavailable(context)
                : PageRedirect.Of(context, ScreenPaths.BatchOf(id)));

    private static Task<IResult> MarkAsync(
        HttpContext context, long id, int place, [AsParameters] SampleReviewSources sources) =>
        GuardedAsync(context, (id, sources), async (found, reviewer) =>
            Answered(context, id, await sources.Desk!.MarkAsync(found.Batch, (place, reviewer), context.RequestAborted).ConfigureAwait(false)));

    private static Task<IResult> ApproveAsync(HttpContext context, long id, [AsParameters] SampleReviewSources sources) =>
        GuardedAsync(context, (id, sources), async (found, reviewer) =>
        {
            var outcome = await sources.Desk!.ApproveAsync(found.Batch, reviewer, context.RequestAborted).ConfigureAwait(false);
            return outcome == BatchReviewOutcome.AlreadyReceived ? await FirstOfAsync(context, reviewer, found.Batch, sources).ConfigureAwait(false) : Answered(context, id, outcome);
        });

    /// <summary>The copy of a file already accepted was rejected as such, and the person is taken to the batch that holds the file, or to the copy when that one cannot be read.</summary>
    private static async Task<IResult> FirstOfAsync(HttpContext context, long reviewer, BatchEntry batch, SampleReviewSources sources)
    {
        var id = batch.Id;
        var rejected = await sources.Register!.ReadAsync(ContentActor.Person(reviewer), [batch.DomainId], id, context.RequestAborted).ConfigureAwait(false);
        return PageRedirect.Of(context, rejected?.PreviousBatch is { } first ? ScreenPaths.BatchOf(first) : ScreenPaths.BatchOf(id));
    }

    private static Task<IResult> ReviewAsync(HttpContext context, long id, [AsParameters] SampleReviewSources sources) =>
        GuardedAsync(context, (id, sources), async (found, reviewer) =>
        {
            // No text is opened while part of the material may be missing, whether the sample was drawn or not.
            if (found.Standing != SubmissionStanding.Ended)
            {
                return ScreenResult.Of(context, typeof(SampleDrawScreen), SampleDrawScreen.Title, DrawOf(found, sources.Desk!.Declared));
            }

            var (outcome, screen, withoutGrant) = await sources.Desk!.ViewAsync(found.Batch, found.Domain, reviewer, context.RequestAborted).ConfigureAwait(false);
            if (outcome == BatchReviewOutcome.Drawn)
            {
                var counts = sources.Counts is { } reading ? await reading.ReadAsync(ContentActor.Person(reviewer), found.Batch.DomainId, id, context.RequestAborted).ConfigureAwait(false) : null;
                return ScreenResult.Of(context, typeof(SampleReviewScreen), SampleReviewScreen.Title, new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    [nameof(SampleReviewScreen.Sample)] = screen,
                    [nameof(SampleReviewScreen.Version)] = counts?.SanitizationVersion,
                    [nameof(SampleReviewScreen.Action)] = ScreenPaths.BatchReviewOf(id),
                    [nameof(SampleReviewScreen.Result)] = context.Request.Query[SampleReviewScreen.ResultKey].ToString(),
                });
            }

            if (outcome == BatchReviewOutcome.NotFound)
            {
                return ScreenResult.NotFound(context);
            }

            if (withoutGrant)
            {
                return ScreenResult.WithoutGrant(context);
            }

            return outcome == BatchReviewOutcome.NotSampled
                ? ScreenResult.Of(context, typeof(SampleDrawScreen), SampleDrawScreen.Title, DrawOf(found, sources.Desk.Declared))
                : ScreenResult.Unavailable(context);
        });

    private static Task<IResult> FindingAsync(
        HttpContext context, long id, int place, [AsParameters] SampleReviewSources sources) =>
        GuardedAsync(context, (id, sources), (_, _) => Task.FromResult<IResult>(RejectionScreen(context, id, place, null, null)));

    private static Task<IResult> RejectAsync(
        HttpContext context, long id, int place, [AsParameters] SampleReviewSources sources) =>
        GuardedAsync(context, (id, sources), async (found, reviewer) =>
        {
            var kind = (await RequestReader.FormAsync(context).ConfigureAwait(false))?[SampleRejectScreen.FindingField].ToString();
            if (SampleTexts.Findings.All(option => option.Value != kind))
            {
                return RejectionScreen(context, id, place, kind, "Escolha o que foi achado.");
            }

            return Answered(context, id, await sources.Desk!.RejectAsync(found.Batch, place, kind!, reviewer, context.RequestAborted).ConfigureAwait(false));
        });

    /// <summary>The confirmation of the refusal, which asks no kind: the item has no text to find anything in, and the refusal tells no personal data found.</summary>
    private static Task<IResult> RefusalAsync(
        HttpContext context, long id, int place, [AsParameters] SampleReviewSources sources) =>
        ConfirmationAsync(context, id, place, withheld: false, sources);

    private static Task<IResult> RefuseAsync(
        HttpContext context, long id, int place, [AsParameters] SampleReviewSources sources) =>
        GuardedAsync(context, (id, sources), async (found, reviewer) =>
            Answered(context, id, await sources.Desk!.RefuseAsync(found.Batch, (place, reviewer), context.RequestAborted).ConfigureAwait(false)));

    /// <summary>The confirmation of the refusal at a withheld item, which asks no kind either: no text of the item is read.</summary>
    private static Task<IResult> WithheldAsync(
        HttpContext context, long id, int place, [AsParameters] SampleReviewSources sources) =>
        ConfirmationAsync(context, id, place, withheld: true, sources);

    private static Task<IResult> RefuseWithheldAsync(
        HttpContext context, long id, int place, [AsParameters] SampleReviewSources sources) =>
        GuardedAsync(context, (id, sources), async (found, reviewer) =>
            Answered(context, id, await sources.Desk!.RefuseWithheldAsync(found.Batch, (place, reviewer), context.RequestAborted).ConfigureAwait(false)));

    /// <summary>The confirmation is shown only where the refusal would be taken; anywhere else the person goes back to the review, with the mark the refusal would give.</summary>
    private static Task<IResult> ConfirmationAsync(HttpContext context, long id, int place, bool withheld, SampleReviewSources sources) =>
        GuardedAsync(context, (id, sources), async (found, reviewer) =>
            await sources.Desk!.BarredAsync(found.Batch, place, reviewer, withheld, context.RequestAborted).ConfigureAwait(false) is { } barred
                ? Answered(context, id, barred)
                : RefusalScreen(context, id, place, withheld));

    private static RazorComponentResult<ScreenFrame> RefusalScreen(HttpContext context, long id, int place, bool withheld) =>
        ScreenResult.Of(context, typeof(SampleRefuseScreen), SampleRefuseScreen.Title, new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(SampleRefuseScreen.Batch)] = id,
            [nameof(SampleRefuseScreen.Position)] = place,
            [nameof(SampleRefuseScreen.Action)] = withheld ? ScreenPaths.BatchWithheldOf(id, place) : ScreenPaths.BatchRefusalOf(id, place),
            [nameof(SampleRefuseScreen.Back)] = ScreenPaths.BatchReviewOf(id),
            [nameof(SampleRefuseScreen.Withheld)] = withheld,
        });

    private static RazorComponentResult<ScreenFrame> RejectionScreen(HttpContext context, long id, int place, string? finding, string? error) =>
        ScreenResult.Of(context, typeof(SampleRejectScreen), SampleRejectScreen.Title, new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(SampleRejectScreen.Batch)] = id,
            [nameof(SampleRejectScreen.Position)] = place,
            [nameof(SampleRejectScreen.Action)] = ScreenPaths.BatchFindingOf(id, place),
            [nameof(SampleRejectScreen.Back)] = ScreenPaths.BatchReviewOf(id),
            [nameof(SampleRejectScreen.Finding)] = finding,
            [nameof(SampleRejectScreen.Error)] = error,
        });

    private static Dictionary<string, object?> DrawOf((BatchEntry Batch, string Domain, SubmissionStanding Standing) found, int? declared) =>
        new(StringComparer.Ordinal)
        {
            [nameof(SampleDrawScreen.Batch)] = found.Batch.Id,
            [nameof(SampleDrawScreen.Domain)] = found.Domain,
            [nameof(SampleDrawScreen.Declared)] = declared,
            [nameof(SampleDrawScreen.Open)] = found.Batch.State == BatchState.Open,
            [nameof(SampleDrawScreen.Standing)] = found.Standing,
            [nameof(SampleDrawScreen.Action)] = ScreenPaths.BatchDrawOf(found.Batch.Id),
            [nameof(SampleDrawScreen.RejectAction)] = ScreenPaths.BatchInterruptedOf(found.Batch.Id),
            [nameof(SampleDrawScreen.Back)] = ScreenPaths.Batches,
        };

    /// <summary>Runs a step for the batch the person may see: one outside the grants is not found, and a database that does not answer leaves the page unavailable, with nothing written.</summary>
    private static async Task<IResult> GuardedAsync(
        HttpContext context, (long Id, SampleReviewSources Sources) request, Func<(BatchEntry Batch, string Domain, SubmissionStanding Standing), long, Task<IResult>> step)
    {
        var services = request.Sources;
        if (services.Desk is null || services.Register is null || services.Listing is null || services.Running is null || RequestReader.SessionOf(context) is not { } reviewer)
        {
            return ScreenResult.Unavailable(context);
        }

        try
        {
            var submissions = services.Running.Look();
            var granted = await GrantedDomains.OfAsync(services.Listing, (context.Features.Get<ScreenReach>() ?? ScreenReach.Nothing).Granted, context.RequestAborted).ConfigureAwait(false);
            return await services.Register.ReadAsync(ContentActor.Person(reviewer), granted.Keys, request.Id, context.RequestAborted).ConfigureAwait(false) is { } batch
                ? await step((batch, granted[batch.DomainId], submissions.Of(batch)), reviewer).ConfigureAwait(false)
                : ScreenResult.NotFound(context);
        }
        catch (Exception unreadable) when (unreadable is NpgsqlException or InvalidOperationException or TimeoutException)
        {
            return ScreenResult.Unavailable(context);
        }
    }
}
