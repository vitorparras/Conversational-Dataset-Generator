using System.Globalization;
using Core.Host.Screens;
using Core.Persistence.Domains;
using Core.Persistence.Ingestion;
using Core.Persistence.People;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The screen of the stock (#611), for the curation of the domain of work: its items, with the filter and the page in the address and both cut by the server, read in the transaction
/// of that domain only. With no domain granted the list is empty and says why. Nothing of the material is read.
/// </summary>
internal static class CollectionScreensEndpoint
{
    private const int Place = 19;

    internal static void Map(IEndpointRouteBuilder endpoints) =>
        _ = endpoints.MapGet(ScreenPaths.Collection, ListAsync).WithMetadata(ScreenAccess.OfFunction(CollectionScreen.Title, Place, PersonFunctions.Curation));

    private static async Task<IResult> ListAsync(HttpContext context, [FromServices] ItemListing? collection, [FromServices] DomainListing? listing)
    {
        if (collection is null || listing is null)
        {
            return ScreenResult.Unavailable(context);
        }

        var query = context.Request.Query;
        var (condition, batch) = (query[CollectionScreen.ConditionKey].ToString(), query[CollectionScreen.BatchKey].ToString());
        var batchId = long.TryParse(batch, NumberStyles.None, CultureInfo.InvariantCulture, out var typed) && typed > 0 ? typed : (long?)null;
        var page = Math.Clamp(int.TryParse(query[CollectionScreen.PageKey], NumberStyles.None, CultureInfo.InvariantCulture, out var asked) ? asked : 1, 1, CollectionScreen.LastPage);
        var active = context.Features.Get<ScreenReach>()?.Active;
        var domainId = active is null ? null : (await GrantedDomains.OfAsync(listing, [active], context.RequestAborted)).Keys.Select(id => (int?)id).FirstOrDefault();
        var filter = new CollectionFilter
        {
            Batch = batchId,
            Condition = CollectionScreen.ConditionOf(condition),
            Skip = (page - 1) * CollectionScreen.Size,
            Take = CollectionScreen.Size + 1,
        };
        var rows = domainId is { } id ? await collection.PageAsync(id, filter, context.RequestAborted) : [];
        var screen = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(CollectionScreen.Domain)] = domainId is null ? null : active,
            [nameof(CollectionScreen.Rows)] = rows.Take(CollectionScreen.Size).ToArray(),
            [nameof(CollectionScreen.Condition)] = condition,
            [nameof(CollectionScreen.Batch)] = batch,
            [nameof(CollectionScreen.BatchError)] = batch.Length > 0 && batchId is null ? CollectionScreen.NotABatch : null,
            [nameof(CollectionScreen.Page)] = page,
            [nameof(CollectionScreen.HasNext)] = rows.Count > CollectionScreen.Size,
        };
        return ScreenResult.Of(context, typeof(CollectionScreen), CollectionScreen.Title, screen);
    }
}
