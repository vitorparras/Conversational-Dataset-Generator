using Core.Host.Screens;
using Core.Persistence.Ingestion;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The screen of the progress, for the evaluation of the domain of work: how far the campaign went and how many batches hold each state, of the domain whole, never a word of the material
/// nor a count of the items by condition (0106). Without a grant in the domain the address answers as one that does not exist.
/// </summary>
internal static class ProgressScreensEndpoint
{
    private const int Place = 30;

    internal static void Map(IEndpointRouteBuilder endpoints) =>
        _ = endpoints.MapGet(ScreenPaths.Progress, ShowAsync).WithMetadata(ScreenAccess.OfFunction(ProgressScreen.Title, Place, ProgressScreen.Evaluation));

    private static async Task<IResult> ShowAsync(HttpContext context, [FromServices] ProgressDesk? desk)
    {
        if (desk is null)
        {
            return ScreenResult.Unavailable(context);
        }

        if (await ActiveDomain.OfAsync(context, desk.DomainIdOfAsync) is not { } acting || RequestReader.SessionOf(context) is not { } reader)
        {
            return ScreenResult.NotFound(context);
        }

        var view = await desk.ReadAsync(reader, acting.Name, acting.Id, context.RequestAborted);
        if (view.Outcome is ProgressOutcome.WithoutGrant)
        {
            return ScreenResult.NotFound(context);
        }

        if (view.Batches is not { } batches)
        {
            return ScreenResult.Unavailable(context);
        }

        var screen = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(ProgressScreen.Domain)] = acting.Name,
            [nameof(ProgressScreen.Batches)] = batches,
            [nameof(ProgressScreen.Campaign)] = view.Campaign,
        };
        return ScreenResult.Of(context, typeof(ProgressScreen), ProgressScreen.Title, screen);
    }
}
