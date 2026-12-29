using System.Globalization;
using Core.Host.Screens;
using Core.Persistence.Custody.Tampering;
using Core.Persistence.People;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>The record of a tampering, by the technical administration, and the decision by which the domain of work exports again, by who curates it: a page each, sent to its own address.</summary>
internal static class TamperingEndpoint
{
    private const string DoneMark = "registrada";

    /// <summary>Who reaches the record, for the screen that offers the way to it.</summary>
    internal static ScreenAccess Access { get; } = ScreenAccess.Unlisted(PersonFunctions.Administration);

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        var curation = ScreenAccess.WithoutEntry(PersonFunctions.Curation);
        _ = endpoints.MapGet(ScreenPaths.Tampering, ShowRecord).WithMetadata(Access);
        _ = endpoints.MapPost(ScreenPaths.Tampering, RecordAsync).WithMetadata(Access);
        _ = endpoints.MapGet(ScreenPaths.TamperingDecision, ShowDecisionAsync).WithMetadata(curation);
        _ = endpoints.MapPost(ScreenPaths.TamperingDecision, DecideAsync).WithMetadata(curation);
    }

    private static RazorComponentResult<ScreenFrame> ShowRecord(HttpContext context) => Page(context, ScreenPaths.Tampering);

    private static async Task<IResult> RecordAsync(HttpContext context, [FromServices] TamperingRecords? records)
    {
        if (records is null)
        {
            return ScreenResult.Unavailable(context);
        }

        var form = await RequestReader.FormAsync(context) ?? FormCollection.Empty;
        var outcome = await records.RecordAsync(RequestReader.ReaderOf(context), form[TamperingScreen.DocumentField], context.RequestAborted);
        return Ended(context, outcome) ?? Page(context, ScreenPaths.Tampering, pending: null, outcome, form);
    }

    private static Task<IResult> ShowDecisionAsync(HttpContext context, [FromServices] ReleaseDesk? desk) => ReleaseScreensEndpoint.ActingAsync(context, desk, async (acting, act) =>
        Page(context, ScreenPaths.TamperingDecision, await acting.Tampering.PendingAsync(act.DomainId, context.RequestAborted)));

    private static Task<IResult> DecideAsync(HttpContext context, [FromServices] ReleaseDesk? desk) => ReleaseScreensEndpoint.ActingAsync(context, desk, async (acting, act) =>
    {
        var form = await RequestReader.FormAsync(context) ?? FormCollection.Empty;
        _ = long.TryParse(form[TamperingScreen.SeenField], NumberStyles.None, CultureInfo.InvariantCulture, out var seen);
        var outcome = await acting.Tampering.DecideAsync(act.DomainId, act.PersonId, seen, form[TamperingScreen.DocumentField], context.RequestAborted);
        return Ended(context, outcome) ?? Page(context, ScreenPaths.TamperingDecision, await acting.Tampering.PendingAsync(act.DomainId, context.RequestAborted), outcome, form);
    });

    private static IResult? Ended(HttpContext context, TamperingOutcome outcome) => outcome switch
    {
        TamperingOutcome.Recorded => ProvenNotice.Redirect(context, context.Request.Path, DoneMark),
        TamperingOutcome.WithoutFunction => ScreenResult.NotFound(context),
        _ => null,
    };

    private static RazorComponentResult<ScreenFrame> Page(HttpContext context, string address, PendingTampering? pending = null, TamperingOutcome? outcome = null, IFormCollection? form = null)
    {
        var page = ScreenResult.Of(context, typeof(TamperingScreen), TamperingScreen.TitleOf(address), new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(TamperingScreen.Address)] = address,
            [nameof(TamperingScreen.Pending)] = pending,
            [nameof(TamperingScreen.Outcome)] = outcome,
            [nameof(TamperingScreen.Document)] = form?[TamperingScreen.DocumentField].ToString(),
            [nameof(TamperingScreen.IsDone)] = ProvenNotice.IsShown(context, address, DoneMark)
        });
        page.StatusCode = outcome == TamperingOutcome.NotRecorded ? StatusCodes.Status503ServiceUnavailable : StatusCodes.Status200OK;
        return page;
    }
}
