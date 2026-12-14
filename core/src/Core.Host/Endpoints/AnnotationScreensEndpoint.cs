using System.Globalization;
using Core.Host.Annotating;
using Core.Host.Screens;
using Core.Persistence.Content.Reading;
using Core.Persistence.People;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The screen that reads an item to annotate (issue 126), for the annotation of the domain of work: the material of the item in its shape, by blocks of a fixed size, with the block,
/// the search, the order and the author in the address (P22, P23, decision 0051). Every item whose text is shown, or searched, is a reading the chain records before the text is
/// opened. The block and the search are read by GET, which the region swaps: the cookie of the session goes on no request another site starts, so no link elsewhere reads in the
/// name of the person. Until the assignment of items, any accepted item of the domain is reached.
/// </summary>
internal static class AnnotationScreensEndpoint
{
    private const int LongestSearch = 200;

    internal static void Map(IEndpointRouteBuilder endpoints) =>
        _ = endpoints.MapGet(ScreenPaths.AnnotationItem, ReadAsync).WithMetadata(ScreenAccess.Unlisted(PersonFunctions.Annotation));

    // An item of another domain or of a batch not accepted answers as an address that does not exist, and reads nothing; telling one from none would read the other domains.
    private static async Task<IResult> ReadAsync(long id, HttpContext context, [FromServices] ReadingDesk? desk)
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

        var view = ViewOf(id, outline, context.Request.Query);
        var opened = view.Search is null ? MaterialBlocks.In(view.Parts, view.Block) : view.Parts;
        var read = await desk.OpenAsync(reader, domain, [.. opened.Where(part => !part.Emptied).Select(part => part.ItemId)], context.RequestAborted);
        return read?.Outcome switch
        {
            null or ContentReadOutcome.NotRecorded or ContentReadOutcome.KeyLossDeclared or ContentReadOutcome.LabelMissing => ScreenResult.Unavailable(context),
            ContentReadOutcome.WithoutGrant => ScreenResult.WithoutGrant(context),
            ContentReadOutcome.NotFound => ScreenResult.NotFound(context),
            ContentReadOutcome.Read => Shown(context, view, read),
            _ => throw new ArgumentOutOfRangeException(nameof(context), read.Outcome, "The reading of the block ended in a way the screen does not answer."),
        };
    }

    // What the address asks, kept only when it holds: a block past the last, an author the material does not hold or a blank search is as if not asked.
    private static MaterialText.View ViewOf(long id, MaterialOutline outline, IQueryCollection query)
    {
        var authors = MaterialBlocks.AuthorsOf(outline.Parts);
        var author = authors.FirstOrDefault(marker => string.Equals(marker, query[MaterialText.AuthorKey].ToString(), StringComparison.Ordinal));
        var newestFirst = string.Equals(query[MaterialText.OrderKey].ToString(), MaterialText.NewestFirst, StringComparison.Ordinal);
        var parts = MaterialBlocks.Ordered(outline.Parts, newestFirst, author);
        var asked = int.TryParse(query[MaterialText.BlockKey], NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 0;
        var block = asked >= 1 && asked <= MaterialBlocks.CountOf(parts.Count) ? asked : MaterialBlocks.BlockOf(parts, id);
        var search = query[MaterialText.SearchKey].ToString().Trim();
        return new MaterialText.View(id, outline.Parts.FirstOrDefault(part => part.ItemId == id)?.Form, parts, block)
        {
            BatchId = outline.BatchId,
            Total = outline.Parts.Count,
            Authors = authors,
            Author = author,
            ByNewest = newestFirst,
            Search = search.Length == 0 ? null : search[..Math.Min(search.Length, LongestSearch)],
        };
    }

    private static RazorComponentResult<ScreenFrame> Shown(HttpContext context, MaterialText.View view, BlockRead read)
    {
        var screen = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(AnnotationScreen.View)] = view,
            [nameof(AnnotationScreen.Texts)] = read.Items.ToDictionary(item => item.RowId),
            [nameof(AnnotationScreen.Term)] = read.Term,
        };
        return ScreenResult.Of(context, typeof(AnnotationScreen), AnnotationScreen.Title, screen);
    }
}
