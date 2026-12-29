using Core.Host.Releasing;
using Core.Host.Screens;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Exporting;
using Core.Persistence.People;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The confirmation of who approved an export and releases one finding of its files: the only page that shows what is written there. To anyone else, and once the approval ran out, it answers as a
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

    /// <summary>Releases for a reason of the list, and leads back to the production, which tells what is still to be released.</summary>
    private static Task<IResult> ReleaseAsync(HttpContext context, long id, long finding, [FromServices] ReleaseDesk? desk) => WithAsync(context, desk, id, finding, async step =>
    {
        var typed = (await RequestReader.FormAsync(context) ?? FormCollection.Empty)[ReleaseDecisionEndpoint.ReasonField].ToString();
        if (Enum.GetValues<ExportReleaseReason>().Where(reason => string.Equals(reason.ToString(), typed, StringComparison.Ordinal)).ToArray() is not [var chosen])
        {
            return await OpenedAsync(step, StatusCodes.Status400BadRequest);
        }

        // The same check as when it opens: what the audit does not find there is not released.
        if (await step.Desk.StretchAsync(step.Act, step.Request, step.Finding, context.RequestAborted) is { Text: null } closed)
        {
            return Page(step, closed, StatusCodes.Status503ServiceUnavailable);
        }

        return (await step.Desk.Releases.ReleaseAsync(step.Act, id, finding, chosen, context.RequestAborted)).Outcome switch
        {
            CampaignOutcome.NotApprover or CampaignOutcome.NotCuration => ScreenResult.NotFound(context),
            CampaignOutcome.NotRecorded => Page(step, new ReleaseStretch(null, IsNotRecorded: true), StatusCodes.Status503ServiceUnavailable),
            _ => ToTheProduction(context, id)
        };
    });

    private static async Task<IResult> OpenedAsync(Step step, int status)
    {
        var stretch = await step.Desk.StretchAsync(step.Act, step.Request, step.Finding, step.Context.RequestAborted);
        return Page(step, stretch, stretch.Text is null ? StatusCodes.Status503ServiceUnavailable : status);
    }

    private static RazorComponentResult<ScreenFrame> Page(Step step, ReleaseStretch stretch, int status)
    {
        var page = ScreenResult.Of(step.Context, typeof(ReleaseFindingScreen), ReleaseFindingScreen.Title, new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(ReleaseFindingScreen.Request)] = step.Request.Id,
            [nameof(ReleaseFindingScreen.Finding)] = step.Finding,
            [nameof(ReleaseFindingScreen.Stretch)] = stretch,
            [nameof(ReleaseFindingScreen.IsMissing)] = status == StatusCodes.Status400BadRequest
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
