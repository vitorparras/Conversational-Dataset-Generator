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
    private const string Removed = "Pessoa removida";

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        ReportScreensEndpoint.Map(endpoints);
        _ = endpoints.MapGet(ScreenPaths.Collection, ListAsync).WithMetadata(ScreenAccess.OfFunction(CollectionScreen.Title, Place, PersonFunctions.Curation));
        _ = endpoints.MapGet(ScreenPaths.CollectionItem, ItemAsync).WithMetadata(ScreenAccess.Unlisted(PersonFunctions.Curation));
        _ = endpoints.MapPost(ScreenPaths.CollectionItem, TextAsync).WithMetadata(ScreenAccess.Unlisted(PersonFunctions.Curation));
    }

    private static async Task<IResult> ListAsync(
        HttpContext context, [FromServices] ItemListing? collection, [FromServices] DomainListing? listing, [FromServices] PersonRegistry? registry)
    {
        if (collection is null || listing is null || registry is null)
        {
            return ScreenResult.Unavailable(context);
        }

        var query = context.Request.Query;
        var (condition, form, batch) = (query[CollectionScreen.ConditionKey].ToString(), query[CollectionScreen.FormKey].ToString(), query[CollectionScreen.BatchKey].ToString());
        var annotation = query[CollectionScreen.MarkingKey].ToString();
        var batchId = long.TryParse(batch, NumberStyles.None, CultureInfo.InvariantCulture, out var typed) && typed > 0 ? typed : (long?)null;
        var (origin, submitter) = (query[CollectionScreen.OriginKey].ToString(), query[CollectionScreen.SubmitterKey].ToString());
        var asked = int.TryParse(query[CollectionScreen.PageKey], NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 1;
        var domain = await ActiveDomain.OfAsync(context, (name, token) => GrantedDomains.IdOfAsync(listing, name, token));
        var filter = new CollectionFilter
        {
            Batch = batchId,
            Condition = CollectionScreen.ConditionOf(condition),
            Annotation = CollectionMarkingTexts.Of(annotation),
            Form = CollectionScreen.FormOf(form),
            Origin = CollectionScreen.OriginOf(origin),
            SubmittedBy = CollectionScreen.SubmitterOf(submitter),
            Take = CollectionScreen.Size,
        };
        var actor = ContentActor.Person(RequestReader.ReaderOf(context));
        var (totals, page, rows) = domain is { } work
            ? await collection.CountedPageAsync(actor, work.Id, filter, asked, CollectionScreen.PagesOf, context.RequestAborted)
            : new CollectionPage(new CollectionTotals(0, 0), 1, []);
        var submitters = domain is { } granted ? await collection.SubmittersAsync(actor, granted.Id, context.RequestAborted) : [];
        var names = await registry.NamesOfAsync(submitters, context.RequestAborted);
        var screen = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(CollectionScreen.Domain)] = domain?.Name,
            [nameof(CollectionScreen.Rows)] = rows,
            [nameof(CollectionScreen.Condition)] = condition,
            [nameof(CollectionScreen.Marking)] = annotation,
            [nameof(CollectionScreen.Form)] = form,
            [nameof(CollectionScreen.Batch)] = batch,
            [nameof(CollectionScreen.Origin)] = origin,
            [nameof(CollectionScreen.Submitter)] = submitter,
            [nameof(CollectionScreen.Submitters)] = submitters.Select(id => new Field.Option(id.ToString(CultureInfo.InvariantCulture), names.GetValueOrDefault(id, Removed))).ToList(),
            [nameof(CollectionScreen.BatchError)] = batch.Length > 0 && batchId is null ? CollectionScreen.NotABatch : null,
            [nameof(CollectionScreen.Page)] = page,
            [nameof(CollectionScreen.Total)] = totals.Items,
            [nameof(CollectionScreen.Batches)] = totals.Batches,
        };
        return ScreenResult.Of(context, typeof(CollectionScreen), CollectionScreen.Title, screen);
    }

    // The facts only: an address never opens the text, so that a page opened again, from the history or from a link, records no reading nobody asked for.
    private static Task<IResult> ItemAsync(long id, HttpContext context, [FromServices] ItemDesk? desk) =>
        context.Request.Query.ContainsKey(ItemScreen.VersionKey) ? Task.FromResult<IResult>(ScreenResult.NotFound(context)) : ShowAsync(id, context, desk, opening: false, seen: null);

    // The text, read and recorded in the request the button posts, and only in the one version the curation reaches.
    private static async Task<IResult> TextAsync(long id, HttpContext context, [FromServices] ItemDesk? desk)
    {
        var form = await RequestReader.FormAsync(context);
        if (form?[ItemScreen.VersionKey].ToString() != ItemScreen.OpenVersion)
        {
            return ScreenResult.NotFound(context);
        }

        var seen = long.TryParse(form[ItemScreen.SeenKey], NumberStyles.None, CultureInfo.InvariantCulture, out var counted) ? counted : -1;
        return await ShowAsync(id, context, desk, opening: true, seen);
    }

    // An item of another domain, of a batch not accepted, or a version the curation does not reach here answers as an address that does not exist, and reads nothing. An item the
    // domain of work does not hold is a refusal the gate would write, with the person in the chain; telling an item of another domain from none would read the other domains.
    // A post whose page saw fewer readings than the chain holds was sent again, by a reload or a resubmission: it answers 409 with the facts and the button, and reads nothing.
    private static async Task<IResult> ShowAsync(long id, HttpContext context, ItemDesk? desk, bool opening, long? seen)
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

        var repeated = opening && facts.Emptied is null && seen != facts.Readings;
        var read = !opening || facts.Emptied is not null || repeated ? null : await desk.TextAsync(reader, domain, id, facts.Readings, context.RequestAborted);
        if (read?.Outcome == ContentReadOutcome.Repeated)
        {
            // Another opening of the same page recorded its reading after the count above: answered as a post sent again, with the count as the chain now holds it.
            return await ShowAsync(id, context, desk, opening: true, seen: -1);
        }

        if (opening && facts.Emptied is null && !repeated && read is null)
        {
            return ScreenResult.Unavailable(context);
        }

        if (read?.Outcome == ContentReadOutcome.WithoutGrant)
        {
            return ScreenResult.WithoutGrant(context);
        }

        var screen = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(ItemScreen.Entry)] = facts.Entry,
            [nameof(ItemScreen.SubmittedAt)] = facts.SubmittedAt,
            [nameof(ItemScreen.SubmittedBy)] = facts.SubmittedBy,
            [nameof(ItemScreen.Emptied)] = facts.Emptied,
            [nameof(ItemScreen.Outcome)] = read?.Outcome,
            [nameof(ItemScreen.Text)] = read?.Text,
            [nameof(ItemScreen.Term)] = read?.Term,
            [nameof(ItemScreen.Readings)] = facts.Readings,
            [nameof(ItemScreen.Repeated)] = repeated,
        };
        var page = ScreenResult.Of(context, typeof(ItemScreen), ItemScreen.Title, screen);
        if (repeated)
        {
            page.StatusCode = StatusCodes.Status409Conflict;
        }

        return page;
    }
}
