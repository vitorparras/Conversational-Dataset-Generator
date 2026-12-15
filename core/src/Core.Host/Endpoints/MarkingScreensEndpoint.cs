using System.Globalization;
using Core.Host.Marking;
using Core.Host.Screens;
using Core.Persistence.Content.Reading;
using Core.Persistence.People;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The screen that reads an item to annotate (issue 126), for the annotation of the domain of work: the material of the item in its shape, by blocks of a fixed size (P22), the block,
/// the search, the order and the author posted by the forms the region swaps (P23, decision 0051), as the stock reads its item. The address shows the outline and opens no text, so
/// that a page opened again, from the history or a reload, records no reading nobody asked for. Every item whose text a post shows, or searches, is a reading the chain records before
/// the text is opened. Only an item assigned to the person is reached, already annotated by them or not; the rest of its material comes along as context.
/// </summary>
internal static class MarkingScreensEndpoint
{
    private const int LongestSearch = 200;

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        _ = endpoints.MapGet(ScreenPaths.MarkingItem, PageAsync).WithMetadata(ScreenAccess.Unlisted(PersonFunctions.Annotation));
        _ = endpoints.MapPost(ScreenPaths.MarkingItem, ReadAsync).WithMetadata(ScreenAccess.Unlisted(PersonFunctions.Annotation));
    }

    private static Task<IResult> PageAsync(long id, HttpContext context, [FromServices] ReadingDesk? desk) => ShowAsync(id, context, desk, form: null);

    private static async Task<IResult> ReadAsync(long id, HttpContext context, [FromServices] ReadingDesk? desk) =>
        await RequestReader.FormAsync(context) is { } form ? await ShowAsync(id, context, desk, form) : ScreenResult.NotFound(context);

    // An item not assigned to the person, of another domain or of a batch not accepted answers as an address that does not exist, and reads nothing; telling one from none would tell of what is not theirs.
    // A post whose page saw fewer readings than the chain holds was sent again, by a reload or a resubmission: it answers 409 with the outline and the button, and reads nothing.
    private static async Task<IResult> ShowAsync(long id, HttpContext context, ReadingDesk? desk, IFormCollection? form)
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

        if (await desk.OutlineAsync(reader, domain, id, context.RequestAborted) is not { } outline)
        {
            await ScreenGate.RefusedAsync(context, AccessRefusal.NotReached);
            return ScreenResult.NotFound(context);
        }

        var all = outline.Parts.Select(part => part.ItemId).ToList();
        var view = ViewOf(id, outline, form) with { Readings = await desk.ReadingsAsync(reader, domain, all, context.RequestAborted) };
        if (form is null)
        {
            return Shown(context, view, null, null);
        }

        var seen = long.TryParse(form[MaterialText.SeenKey], NumberStyles.None, CultureInfo.InvariantCulture, out var counted) ? counted : -1;
        if (seen != view.Readings)
        {
            var page = Shown(context, view with { Repeated = true }, null, null);
            page.StatusCode = StatusCodes.Status409Conflict;
            return page;
        }

        var opened = view.Searched ? view.Parts : MaterialBlocks.In(view.Parts, view.Block);
        var read = await desk.OpenAsync(reader, domain, [.. opened.Where(part => !part.Emptied).Select(part => part.ItemId)], context.RequestAborted);
        return read?.Outcome switch
        {
            null or ContentReadOutcome.NotRecorded or ContentReadOutcome.KeyLossDeclared or ContentReadOutcome.LabelMissing => ScreenResult.Unavailable(context),
            ContentReadOutcome.WithoutGrant => ScreenResult.WithoutGrant(context),
            ContentReadOutcome.NotFound => ScreenResult.NotFound(context),
            ContentReadOutcome.Read => Shown(
                context, view with { Readings = await desk.ReadingsAsync(reader, domain, all, context.RequestAborted) }, read.Items.ToDictionary(item => item.RowId), read.Term),
            _ => throw new ArgumentOutOfRangeException(nameof(context), read.Outcome, "The reading of the block ended in a way the screen does not answer."),
        };
    }

    // What the post asks, kept only when it holds: a block past the last, an author the material does not hold or a blank search is as if not asked. The address asks nothing.
    // Only the button of the search opens the whole material; the term a block posts only marks the findings of that block.
    private static MaterialText.View ViewOf(long id, MaterialOutline outline, IFormCollection? form)
    {
        string Asked(string key) => form?[key].ToString() ?? string.Empty;
        var authors = MaterialBlocks.AuthorsOf(outline.Parts);
        var author = authors.FirstOrDefault(marker => string.Equals(marker, Asked(MaterialText.AuthorKey), StringComparison.Ordinal));
        var newestFirst = string.Equals(Asked(MaterialText.OrderKey), MaterialText.NewestFirst, StringComparison.Ordinal);
        var parts = MaterialBlocks.Ordered(outline.Parts, newestFirst, author);
        var asked = int.TryParse(Asked(MaterialText.BlockKey), NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 0;
        var block = asked >= 1 && asked <= MaterialBlocks.CountOf(parts.Count) ? asked : MaterialBlocks.BlockOf(parts, id);
        var search = Asked(MaterialText.SearchKey).Trim();
        var term = search.Length == 0 ? null : search[..Math.Min(search.Length, LongestSearch)];
        return new MaterialText.View(id, outline.Parts.FirstOrDefault(part => part.ItemId == id)?.Form, parts, block)
        {
            BatchId = outline.BatchId,
            Total = outline.Parts.Count,
            Authors = authors,
            Author = author,
            ByNewest = newestFirst,
            Search = term,
            Searched = term is not null && string.Equals(Asked(MaterialText.ActKey), MaterialText.SearchAct, StringComparison.Ordinal),
        };
    }

    private static RazorComponentResult<ScreenFrame> Shown(HttpContext context, MaterialText.View view, IReadOnlyDictionary<long, ContentReadResult>? texts, string? term)
    {
        var screen = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(MarkingScreen.View)] = view,
            [nameof(MarkingScreen.Texts)] = texts,
            [nameof(MarkingScreen.Term)] = term,
        };
        return ScreenResult.Of(context, typeof(MarkingScreen), MarkingScreen.Title, screen);
    }
}
