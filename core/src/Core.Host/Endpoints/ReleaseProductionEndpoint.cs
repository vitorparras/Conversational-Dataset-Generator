using Core.Host.Releasing;
using Core.Host.Screens;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Exporting;
using Core.Persistence.People;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>The production of an export: whoever asked for it sends it to be produced, and the curation of the domain follows it. A request never approved leads to its own page.</summary>
internal static class ReleaseProductionEndpoint
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        var access = ScreenAccess.WithoutEntry(PersonFunctions.Curation);
        _ = endpoints.MapGet(ScreenPaths.ReleaseProduction, ShowAsync).WithMetadata(access);
        _ = endpoints.MapPost(ScreenPaths.ReleaseProduce, ProduceAsync).WithMetadata(access);
        ReleaseFindingEndpoint.Map(endpoints);
        ReleaseDeliveryEndpoint.Map(endpoints);
    }

    private static Task<IResult> ShowAsync(HttpContext context, long id, [FromServices] ReleaseDesk? desk) =>
        ReleaseScreensEndpoint.ActingAsync(context, desk, (acting, act) => PageAsync(context, acting, act, id));

    private static Task<IResult> ProduceAsync(HttpContext context, long id, [FromServices] ReleaseDesk? desk) => ReleaseScreensEndpoint.ActingAsync(context, desk, async (acting, act) =>
        await acting.RequestAsync(act, id, context.RequestAborted) switch
        {
            { Handover: not null } => PageRedirect.Of(context, ScreenPaths.ReleaseOf(ScreenPaths.ReleaseDelivery, id)),

            // Before the limit is counted: a request sent by mistake does not hold the right one.
            { } asked when asked.RequestedBy == act.PersonId => await HeldAsync(context, acting, act, id)
                ?? (await acting.Runs.AskAsync(act, id, context.RequestAborted)).Outcome switch
                {
                    ExportRunAskOutcome.NotOfThisPerson => ScreenResult.NotFound(context),
                    ExportRunAskOutcome.ChainBroken => await PageAsync(context, acting, act, id, isChainBroken: true),
                    _ => PageRedirect.Of(context, ScreenPaths.ReleaseOf(ScreenPaths.ReleaseProduction, id))
                },
            _ => ScreenResult.NotFound(context)
        });

    // A production still open is only followed: with the wait in the address, the page would say to try again once it ends.
    private static async Task<IResult?> HeldAsync(HttpContext context, ReleaseDesk desk, CampaignAct act, long id)
    {
        var production = ScreenPaths.ReleaseOf(ScreenPaths.ReleaseProduction, id);
        var refused = Repetition.Refused(context, desk.Producing, production);
        return refused is not null && await desk.Runs.LastAsync(act, id, context.RequestAborted) is { EndedAt: null }
            ? PageRedirect.Of(context, production)
            : refused;
    }

    private static async Task<IResult> PageAsync(HttpContext context, ReleaseDesk desk, CampaignAct act, long id, bool isChainBroken = false)
    {
        var stopped = context.RequestAborted;
        if (await desk.RequestAsync(act, id, stopped) is not { } request)
        {
            return ScreenResult.NotFound(context);
        }

        if (request.Standing is not (ExportRequestStanding.Approved or ExportRequestStanding.Expired))
        {
            return PageRedirect.Of(context, ScreenPaths.ReleaseOf(ScreenPaths.ReleaseDecision, id));
        }

        var run = await desk.Runs.LastAsync(act, id, stopped);
        var note = run is null ? null : desk.Progress.Of(id, run.Id);
        var brokenAt = isChainBroken || (run is { EndedAt: null } && note is { IsPutOff: true, At: ExportRunCheck.Chain }) ? await desk.BrokenAtAsync(stopped) : null;
        var isTampered = await desk.Tampering.PendingAsync(act.DomainId, stopped) is not null;
        var page = ScreenResult.Of(context, typeof(ReleaseProductionScreen), ReleaseProductionScreen.TitleOf(id), new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(ReleaseProductionScreen.Decision)] = new ReleaseDecision(request, run is { EndedAt: null } ? null : await desk.MeasuredAsync(act.DomainId, request, stopped)),
            [nameof(ReleaseProductionScreen.Run)] = run,
            [nameof(ReleaseProductionScreen.Note)] = note,
            [nameof(ReleaseProductionScreen.Kept)] = run?.StoppedAt == ExportRunCheck.Residue ? await desk.Releases.FindingsAsync(act, id, stopped) : null,
            [nameof(ReleaseProductionScreen.IsOwn)] = request.RequestedBy == act.PersonId,
            [nameof(ReleaseProductionScreen.IsChainBroken)] = (isChainBroken && !isTampered) || brokenAt is not null,
            [nameof(ReleaseProductionScreen.BrokenAt)] = brokenAt,
            [nameof(ReleaseProductionScreen.IsTampered)] = isTampered,
            [nameof(ReleaseProductionScreen.Wait)] = Repetition.WaitOf(context, desk.Producing),
            [nameof(ReleaseProductionScreen.Released)] = context.Request.Query.ContainsKey(ReleaseProductionScreen.ReleasedMark)
        });
        page.StatusCode = isChainBroken ? StatusCodes.Status503ServiceUnavailable : StatusCodes.Status200OK;
        return page;
    }
}
