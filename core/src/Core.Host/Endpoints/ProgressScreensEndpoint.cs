using System.Globalization;
using Core.Host.Screens;
using Core.Persistence.Ingestion;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The screen of the progress, for the evaluation of the domain of work: how many items hold each condition and how many batches hold each state, of the domain whole or of one batch
/// in the address, never a word of the material. Without a grant in the domain, or for a batch the domain does not have, the address answers as one that does not exist.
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

        var batch = context.Request.Query[ProgressScreen.BatchKey].ToString();
        long? batchId = long.TryParse(batch, NumberStyles.None, CultureInfo.InvariantCulture, out var typed) && typed > 0 ? typed : null;
        if (await ActiveDomain.OfAsync(context, desk.DomainIdOfAsync) is not { } acting || RequestReader.SessionOf(context) is not { } reader || (batch.Length > 0 && batchId is null))
        {
            return ScreenResult.NotFound(context);
        }

        var view = await desk.ReadAsync(reader, acting.Name, acting.Id, batchId, context.RequestAborted);
        if (view.Outcome is ProgressOutcome.WithoutGrant or ProgressOutcome.NotFound)
        {
            return ScreenResult.NotFound(context);
        }

        if (view.Items is not { } items)
        {
            return ScreenResult.Unavailable(context);
        }

        var screen = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(ProgressScreen.Domain)] = acting.Name,
            [nameof(ProgressScreen.Batch)] = batchId,
            [nameof(ProgressScreen.Items)] = items,
            [nameof(ProgressScreen.Batches)] = view.Batches,
            [nameof(ProgressScreen.PublishedAt)] = view.PublishedAt,
            [nameof(ProgressScreen.PublishedSince)] = view.PublishedSince,
            [nameof(ProgressScreen.Campaign)] = view.Campaign,
        };
        return ScreenResult.Of(context, typeof(ProgressScreen), ProgressScreen.Title, screen);
    }
}
