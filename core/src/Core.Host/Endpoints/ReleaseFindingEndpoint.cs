using Core.Host.Releasing;
using Core.Host.Screens;
using Core.Ingestion.Contracts.Residue;
using Core.Persistence.Content;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Content.Reporting;
using Core.Persistence.People;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The confirmation of who approved an export and releases one finding of its files, or reports it as personal data: the only page that shows what is written there. To anyone else, and once the approval ran out, it answers as a
/// route that is not there; what is written goes in no address, title or log.
/// </summary>
internal static class ReleaseFindingEndpoint
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        var access = ScreenAccess.WithoutEntry(PersonFunctions.Curation);
        _ = endpoints.MapGet(ScreenPaths.ReleaseFinding, ShowAsync).WithMetadata(access);
        _ = endpoints.MapPost(ScreenPaths.ReleaseFinding, ReleaseAsync).WithMetadata(access);
    }

    private static Task<IResult> ShowAsync(HttpContext context, long id, long finding, [FromServices] ReleaseDesk? desk) =>
        WithAsync(context, desk, id, finding, step => OpenedAsync(step, StatusCodes.Status200OK));

    /// <summary>Releases for a reason of the list, and leads back to the production, which tells what is still to be released; or reports, from the other form of the page.</summary>
    private static Task<IResult> ReleaseAsync(
        HttpContext context, long id, long finding, [FromServices] ReleaseDesk? desk, [FromServices] PersonalDataReports? reports, [FromServices] Annotations? store) => WithAsync(context, desk, id, finding, async step =>
    {
        var form = await RequestReader.FormAsync(context) ?? FormCollection.Empty;
        if (form.ContainsKey(ReleaseFindingScreen.ReportField))
        {
            return reports is null || store is null ? ScreenResult.Unavailable(context) : await ReportAsync(step, reports, store);
        }

        var typed = form[ReleaseDecisionEndpoint.ReasonField].ToString();
        if (Enum.GetValues<ExportReleaseReason>().Where(reason => string.Equals(reason.ToString(), typed, StringComparison.Ordinal)).ToArray() is not [var chosen])
        {
            return await OpenedAsync(step, StatusCodes.Status400BadRequest);
        }

        // The same check as when it opens: what the audit does not find there is not released.
        if (await step.Desk.StretchAsync(step.Act, step.Request, step.Finding, context.RequestAborted) is { Text: null } closed)
        {
            return await PageAsync(step, closed, StatusCodes.Status503ServiceUnavailable);
        }

        return (await step.Desk.Releases.ReleaseAsync(step.Act, id, finding, chosen, context.RequestAborted)).Outcome switch
        {
            CampaignOutcome.Done => PageRedirect.Of(context, $"{ScreenPaths.ReleaseOf(ScreenPaths.ReleaseProduction, id)}?{ReleaseProductionScreen.ReleasedMark}"),
            CampaignOutcome.NotApprover or CampaignOutcome.NotCuration => ScreenResult.NotFound(context),
            CampaignOutcome.NotRecorded => await PageAsync(step, new ReleaseStretch(null, IsNotRecorded: true), StatusCodes.Status503ServiceUnavailable),
            _ => ToTheProduction(context, id)
        };
    });

    /// <summary>Reports the place of the finding, never what is written there, for someone else of the curation to decide; only while the audit still finds it in the text of the item.</summary>
    private static async Task<IResult> ReportAsync(Step step, PersonalDataReports reports, Annotations store)
    {
        var (act, place, gone) = (step.Act, step.Finding.Place, step.Context.RequestAborted);

        // The clearance before the text: one written again in between is another, and the report is refused.
        if (step.Finding.Item is not { } item || await store.ClearanceOfAsync(act.PersonId, act.DomainId, item, gone) is not { } clearance)
        {
            return await OpenedAsync(step, StatusCodes.Status409Conflict);
        }

        // Shown as it was opened here: opening it again would be a second reading in the chain.
        var stretch = await step.Desk.StretchAsync(act, step.Request, step.Finding, gone);
        if (!stretch.IsInText)
        {
            return await PageAsync(step, stretch, stretch.Text is null ? StatusCodes.Status503ServiceUnavailable : StatusCodes.Status409Conflict);
        }

        var motive = place.Kind switch { ResidueKind.Contact => ReportMotive.Contact, ResidueKind.MapName => ReportMotive.Name, _ => ReportMotive.Other };
        return await reports.RecordAsync(new ReportRequest(act.PersonId, act.DomainId, [new AnnotationSupport(item, 1, place.Start, place.End, clearance)], motive), gone) switch
        {
            ReportOutcome.Recorded => PageRedirect.Of(step.Context, $"{ScreenPaths.Reports}?{ReportsScreen.ReportedMark}"),
            ReportOutcome.WithoutGrant or ReportOutcome.ItemNotFound => ScreenResult.NotFound(step.Context),
            ReportOutcome.TextChanged => await PageAsync(step, new ReleaseStretch(null) { IsReplaced = true }, StatusCodes.Status409Conflict),
            _ => await PageAsync(step, new ReleaseStretch(null, IsNotRecorded: true), StatusCodes.Status503ServiceUnavailable)
        };
    }

    private static async Task<IResult> OpenedAsync(Step step, int status)
    {
        var stretch = await step.Desk.StretchAsync(step.Act, step.Request, step.Finding, step.Context.RequestAborted);
        return await PageAsync(step, stretch, stretch.Text is null ? StatusCodes.Status503ServiceUnavailable : status);
    }

    private static async Task<IResult> PageAsync(Step step, ReleaseStretch stretch, int status)
    {
        var page = ScreenResult.Of(step.Context, typeof(ReleaseFindingScreen), ReleaseFindingScreen.Title, new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(ReleaseFindingScreen.Request)] = step.Request.Id,
            [nameof(ReleaseFindingScreen.Finding)] = step.Finding,
            [nameof(ReleaseFindingScreen.Stretch)] = stretch,
            [nameof(ReleaseFindingScreen.IsMissing)] = status == StatusCodes.Status400BadRequest,
            [nameof(ReleaseFindingScreen.IsTampered)] = stretch.Text is null && await step.Desk.Tampering.PendingAsync(step.Act.DomainId, step.Context.RequestAborted) is not null
        });
        page.StatusCode = status;
        return page;
    }

    /// <summary>The finding of the address, only for who may release it; one already released leads to the production.</summary>
    private static Task<IResult> WithAsync(HttpContext context, ReleaseDesk? desk, long id, long finding, Func<Step, Task<IResult>> next) =>
        ReleaseScreensEndpoint.ActingAsync(context, desk, async (acting, act) =>
        {
            var kept = await acting.Releases.FindingsAsync(act, id, context.RequestAborted);
            if (!kept.MayRelease || kept.Found.FirstOrDefault(one => one.Id == finding) is not { } found || await acting.RequestAsync(act, id, context.RequestAborted) is not { } request)
            {
                return ScreenResult.NotFound(context);
            }

            return found.IsReleased ? ToTheProduction(context, id) : await next(new Step(context, acting, act, request, found));
        });

    private static IResult ToTheProduction(HttpContext context, long id) => PageRedirect.Of(context, ScreenPaths.ReleaseOf(ScreenPaths.ReleaseProduction, id));

    /// <summary>A finding the person may release, on the way to a page.</summary>
    private sealed record Step(HttpContext Context, ReleaseDesk Desk, CampaignAct Act, AskedExport Request, KeptFinding Finding);
}
