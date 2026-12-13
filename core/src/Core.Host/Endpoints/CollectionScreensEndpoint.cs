using System.Globalization;
using Core.Host.Screens;
using Core.Persistence.Content;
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

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        _ = endpoints.MapGet(ScreenPaths.Collection, ListAsync).WithMetadata(ScreenAccess.OfFunction(CollectionScreen.Title, Place, PersonFunctions.Curation));
        _ = endpoints.MapGet(ScreenPaths.CollectionItem, ItemAsync).WithMetadata(ScreenAccess.Unlisted(PersonFunctions.Curation));
    }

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
        var domainId = await DomainOfWorkAsync(listing, active, context.RequestAborted);
        var filter = new CollectionFilter
        {
            Batch = batchId,
            Condition = CollectionScreen.ConditionOf(condition),
            Skip = (page - 1) * CollectionScreen.Size,
            Take = CollectionScreen.Size + 1,
        };
        var rows = domainId is { } id ? await collection.PageAsync(ContentActor.Person(RequestReader.ReaderOf(context)), id, filter, context.RequestAborted) : [];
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

    // An item of another domain, of a batch not accepted, or a version the curation does not reach here answers as an address that does not exist, and reads nothing. An item the
    // domain of work does not hold is a refusal the gate would write, with the person in the chain; telling an item of another domain from none would read the other domains.
    private static async Task<IResult> ItemAsync(long id, HttpContext context, [FromServices] ItemDesk? desk)
    {
        if (desk is null)
        {
            return ScreenResult.Unavailable(context);
        }

        var version = context.Request.Query[ItemScreen.VersionKey].ToString();
        var domainId = (await ActiveDomain.OfAsync(context, desk.DomainIdOfAsync))?.Id;
        if (id <= 0 || domainId is not { } domain || RequestReader.SessionOf(context) is not { } reader || version is not ("" or ItemScreen.OpenVersion))
        {
            return ScreenResult.NotFound(context);
        }

        if (await desk.FactsAsync(reader, domain, id, context.RequestAborted) is not { } facts)
        {
            await ScreenGate.RefusedAsync(context, AccessRefusal.NotReached);
            return ScreenResult.NotFound(context);
        }

        var read = version.Length == 0 || facts.Emptied is not null ? null : await desk.TextAsync(reader, domain, id, context.RequestAborted);
        if (version.Length > 0 && facts.Emptied is null && read is null)
        {
            return ScreenResult.Unavailable(context);
        }

        var screen = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(ItemScreen.Entry)] = facts.Entry,
            [nameof(ItemScreen.SubmittedAt)] = facts.SubmittedAt,
            [nameof(ItemScreen.SubmittedBy)] = facts.SubmittedBy,
            [nameof(ItemScreen.Emptied)] = facts.Emptied,
            [nameof(ItemScreen.Outcome)] = read?.Outcome,
            [nameof(ItemScreen.Text)] = read?.Text,
        };
        return ScreenResult.Of(context, typeof(ItemScreen), ItemScreen.Title, screen);
    }

    private static async Task<int?> DomainOfWorkAsync(DomainListing listing, string? active, CancellationToken cancellationToken) =>
        active is null ? null : (await GrantedDomains.OfAsync(listing, [active], cancellationToken)).Keys.Select(id => (int?)id).FirstOrDefault();
}
