using Core.Host.Screens;
using Core.Persistence.Content.Reading;
using Core.Persistence.People;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// An export from the asking to the delivery, only read: what each person did, the manifest and who receives it, whose reading enters the chain before it is opened. A request that is not of the domain
/// of who curates it answers as a route that is not there.
/// </summary>
internal static class ReleaseHistoryEndpoint
{
    internal static void Map(IEndpointRouteBuilder endpoints) =>
        _ = endpoints.MapGet(ScreenPaths.ReleaseHistory, ShowAsync).WithMetadata(ScreenAccess.WithoutEntry(PersonFunctions.Curation));

    private static Task<IResult> ShowAsync(HttpContext context, long id, [FromServices] ReleaseDesk? desk) => ReleaseScreensEndpoint.ActingAsync(context, desk, async (acting, act) =>
    {
        if (await acting.HistoryAsync(act, id, context.RequestAborted) is not { } request
            || await acting.PartiesAsync(act, id, context.RequestAborted) is not { Outcome: not ContentReadOutcome.NotFound } parties)
        {
            return ScreenResult.NotFound(context);
        }

        var page = ScreenResult.Of(context, typeof(ReleaseHistoryScreen), ReleaseHistoryScreen.TitleOf(id), new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(ReleaseHistoryScreen.Request)] = request,
            [nameof(ReleaseHistoryScreen.Parties)] = parties
        });
        page.StatusCode = parties.Outcome == ContentReadOutcome.Read ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable;
        return page;
    });
}
