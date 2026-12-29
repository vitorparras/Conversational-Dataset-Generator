using System.Globalization;
using Core.Host.Releasing;
using Core.Host.Screens;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Content.Reading;
using Core.Persistence.People;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>The delivery of an export: whoever asked for it confirms and takes the file, once, and the curation of the domain sees the mark it left with. With no file ready, the production is shown.</summary>
internal static class ReleaseDeliveryEndpoint
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        var access = ScreenAccess.WithoutEntry(PersonFunctions.Curation);
        _ = endpoints.MapGet(ScreenPaths.ReleaseDelivery, (HttpContext context, long id, [FromServices] ReleaseDesk? desk) => AnswerAsync(context, desk, id, retrieves: false)).WithMetadata(access);
        _ = endpoints.MapPost(ScreenPaths.ReleaseRetrieve, (HttpContext context, long id, [FromServices] ReleaseDesk? desk) => AnswerAsync(context, desk, id, retrieves: true)).WithMetadata(access);
    }

    private static Task<IResult> AnswerAsync(HttpContext context, ReleaseDesk? desk, long id, bool retrieves) => ReleaseScreensEndpoint.ActingAsync(context, desk, async (acting, act) =>
    {
        var stopped = context.RequestAborted;
        if (await acting.RequestAsync(act, id, stopped) is not { } request || (retrieves && request.RequestedBy != act.PersonId))
        {
            return ScreenResult.NotFound(context);
        }

        var delivery = await acting.Deliveries.OfAsync(act, id, stopped);
        var run = await acting.Runs.LastAsync(act, id, stopped);
        if (delivery is null && run?.Content is null)
        {
            return PageRedirect.Of(context, ScreenPaths.ReleaseOf(ScreenPaths.ReleaseProduction, id));
        }

        var refusal = (delivery, request.Standing) switch
        {
            (not null, _) => ReleaseHandoverOutcome.AlreadyTaken,
            (_, not ExportRequestStanding.Approved) => ReleaseHandoverOutcome.Ended,
            _ when retrieves => null,
            _ => ReleaseHandover.RefusalOf(new ReleaseDecision(request, await acting.MeasuredAsync(act.DomainId, request, stopped)))
        };
        if (retrieves && refusal is null)
        {
            var handed = await acting.Handover.HandAsync(act, request, run!.Content!, stopped);
            if (handed.Archive is { } archive)
            {
                context.Response.Headers.CacheControl = "no-store";
                return Results.Bytes(archive, "application/zip", string.Create(CultureInfo.InvariantCulture, $"exportacao-{id}.zip"));
            }

            refusal = handed.Outcome;
            delivery = await acting.Deliveries.OfAsync(act, id, stopped);
        }

        var isTampered = await acting.Tampering.PendingAsync(act.DomainId, stopped) is not null;
        var parties = refusal is null && !isTampered && request.RequestedBy == act.PersonId ? await acting.PartiesAsync(act, id, stopped) : null;
        if (refusal == ReleaseHandoverOutcome.NotOfThisPerson || parties?.Outcome == ContentReadOutcome.NotFound)
        {
            return ScreenResult.NotFound(context);
        }

        var page = ScreenResult.Of(context, typeof(ReleaseDeliveryScreen), ReleaseDeliveryScreen.TitleOf(id), new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(ReleaseDeliveryScreen.Request)] = request,
            [nameof(ReleaseDeliveryScreen.Requester)] = await acting.NameOfAsync(request.RequestedBy, stopped),
            [nameof(ReleaseDeliveryScreen.Delivery)] = delivery,
            [nameof(ReleaseDeliveryScreen.Parties)] = parties,
            [nameof(ReleaseDeliveryScreen.Refusal)] = refusal,
            [nameof(ReleaseDeliveryScreen.IsOwn)] = request.RequestedBy == act.PersonId,
            [nameof(ReleaseDeliveryScreen.IsTampered)] = isTampered
        });
        page.StatusCode = (parties, refusal) switch
        {
            ({ Outcome: not ContentReadOutcome.Read }, _) or (_, ReleaseHandoverOutcome.NotRecorded) => StatusCodes.Status503ServiceUnavailable,
            _ when retrieves => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status200OK
        };
        return page;
    });
}
