using System.Globalization;
using Core.Host.Screens;
using Core.Persistence.Content;
using Core.Persistence.Content.Reading;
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
        _ = endpoints.MapPost(ScreenPaths.CollectionItem, TextAsync).WithMetadata(ScreenAccess.Unlisted(PersonFunctions.Curation));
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
        var domain = await ActiveDomain.OfAsync(context, (name, token) => GrantedDomains.IdOfAsync(listing, name, token));
        var filter = new CollectionFilter
        {
            Batch = batchId,
            Condition = CollectionScreen.ConditionOf(condition),
            Form = CollectionScreen.FormOf(form),
            Take = CollectionScreen.Size,
        };
        var (totals, page, rows) = domain is { } work ? await PageOfAsync(collection, context, work.Id, filter, asked) : (new CollectionTotals(0, 0), 1, []);
        var screen = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(CollectionScreen.Domain)] = domain?.Name,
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

    // The facts only: an address never opens the text, so that a page opened again, from the history or from a link, records no reading nobody asked for.
    private static Task<IResult> ItemAsync(long id, HttpContext context, [FromServices] ItemDesk? desk) =>
        context.Request.Query.ContainsKey(ItemScreen.VersionKey) ? Task.FromResult<IResult>(ScreenResult.NotFound(context)) : ShowAsync(id, context, desk, opening: false);

    // The text, read and recorded in the request the button posts, and only in the one version the curation reaches.
    private static async Task<IResult> TextAsync(long id, HttpContext context, [FromServices] ItemDesk? desk)
    {
        var form = context.Request.HasFormContentType ? await context.Request.ReadFormAsync(context.RequestAborted) : null;
        return form?[ItemScreen.VersionKey].ToString() == ItemScreen.OpenVersion ? await ShowAsync(id, context, desk, opening: true) : ScreenResult.NotFound(context);
    }

    // An item of another domain, of a batch not accepted, or a version the curation does not reach here answers as an address that does not exist, and reads nothing. An item the
    // domain of work does not hold is a refusal the gate would write, with the person in the chain; telling an item of another domain from none would read the other domains.
    private static async Task<IResult> ShowAsync(long id, HttpContext context, ItemDesk? desk, bool opening)
    {
        if (desk is null)
        {
            return ScreenResult.Unavailable(context);
        }

        var active = await ActiveDomain.OfAsync(context, desk.DomainIdOfAsync);
        if (id <= 0 || active is not { Id: var domain } || RequestReader.SessionOf(context) is not { } reader)
        {
            return ScreenResult.NotFound(context);
        }

        if (await desk.FactsAsync(reader, domain, id, context.RequestAborted) is not { } facts)
        {
            await ScreenGate.RefusedAsync(context, AccessRefusal.NotReached);
            return ScreenResult.NotFound(context);
        }

        var read = !opening || facts.Emptied is not null ? null : await desk.TextAsync(reader, domain, id, context.RequestAborted);
        if (opening && facts.Emptied is null && read is null)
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
            [nameof(ItemScreen.Term)] = read?.Outcome == ContentReadOutcome.Read ? await desk.TermAsync(reader, active.Name, context.RequestAborted) : null,
        };
        return ScreenResult.Of(context, typeof(ItemScreen), ItemScreen.Title, screen);
    }
}
