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
        var (condition, form, batch) = (query[CollectionScreen.ConditionKey].ToString(), query[CollectionScreen.FormKey].ToString(), query[CollectionScreen.BatchKey].ToString());
        var batchId = long.TryParse(batch, NumberStyles.None, CultureInfo.InvariantCulture, out var typed) && typed > 0 ? typed : (long?)null;
        var asked = int.TryParse(query[CollectionScreen.PageKey], NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 1;
        var active = context.Features.Get<ScreenReach>()?.Active;
        var domainId = await DomainOfWorkAsync(listing, active, context.RequestAborted);
        var filter = new CollectionFilter
        {
            Batch = batchId,
            Condition = CollectionScreen.ConditionOf(condition),
            Form = CollectionScreen.FormOf(form),
            Take = CollectionScreen.Size,
        };
        var (totals, page, rows) = domainId is { } id ? await PageOfAsync(collection, context, id, filter, asked) : (new CollectionTotals(0, 0), 1, []);
        var screen = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(CollectionScreen.Domain)] = domainId is null ? null : active,
            [nameof(CollectionScreen.Rows)] = rows,
            [nameof(CollectionScreen.Condition)] = condition,
            [nameof(CollectionScreen.Form)] = form,
            [nameof(CollectionScreen.Batch)] = batch,
            [nameof(CollectionScreen.BatchError)] = batch.Length > 0 && batchId is null ? CollectionScreen.NotABatch : null,
            [nameof(CollectionScreen.Page)] = page,
            [nameof(CollectionScreen.Total)] = totals.Items,
            [nameof(CollectionScreen.Batches)] = totals.Batches,
        };
        return ScreenResult.Of(context, typeof(CollectionScreen), CollectionScreen.Title, screen);
    }

    /// <summary>The totals of the filter and the page asked, which a page past the last turns into the last, read in the domain of work.</summary>
    private static async Task<(CollectionTotals Totals, int Page, IReadOnlyList<CollectionEntry> Rows)> PageOfAsync(
        ItemListing collection, HttpContext context, int domainId, CollectionFilter filter, int asked)
    {
        var actor = ContentActor.Person(RequestReader.ReaderOf(context));
        var totals = await collection.TotalsAsync(actor, domainId, filter, context.RequestAborted);
        var page = Math.Clamp(asked, 1, CollectionScreen.PagesOf(totals.Items));
        return (totals, page, await collection.PageAsync(actor, domainId, filter with { Skip = (page - 1) * CollectionScreen.Size }, context.RequestAborted));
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
