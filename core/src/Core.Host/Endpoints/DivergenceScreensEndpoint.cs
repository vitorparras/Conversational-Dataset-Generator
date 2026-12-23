using System.Globalization;
using Core.Host.Marking;
using Core.Host.Screens;
using Core.Persistence.Content;
using Core.Persistence.Content.Arbitrating;
using Core.Persistence.Content.Reading;
using Core.Persistence.People;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The divergences of the domain of work, for who resolves them: the ones that wait, the oldest first, and one of them, with its two readings side by side and nothing of who made them.
/// The address of one opens no text; the block of the material is opened by a post, each text a reading the chain records first. A divergence that is not of the domain, or whose item
/// the person annotated, answers as an address that does not exist.
/// </summary>
internal static class DivergenceScreensEndpoint
{
    /// <summary>What the address of the list carries the proof of a decision recorded under.</summary>
    internal const string RecordedMark = "gravada";

    private const int Place = 27;

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        _ = endpoints.MapGet(ScreenPaths.Divergences, ListAsync).WithMetadata(ScreenAccess.OfFunction(DivergencesScreen.Entry, Place, PersonFunctions.Arbitration));
        _ = endpoints.MapGet(ScreenPaths.Divergence, PageAsync).WithMetadata(ScreenAccess.Unlisted(PersonFunctions.Arbitration));
        _ = endpoints.MapPost(ScreenPaths.Divergence, PostAsync).WithMetadata(ScreenAccess.Unlisted(PersonFunctions.Arbitration));
    }

    private static async Task<IResult> ListAsync(HttpContext context, [FromServices] DivergenceDesk? desk, [FromServices] OpenedForms? opened)
    {
        if (desk is null)
        {
            return ScreenResult.Unavailable(context);
        }

        var query = context.Request.Query;
        var asked = int.TryParse(query[DivergencesScreen.PageKey], NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 1;
        var domain = await ActiveDomain.OfAsync(context, desk.DomainIdOfAsync);
        var screen = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(DivergencesScreen.Waiting)] = domain is null
                ? null
                : await desk.Divergences.QueueAsync(domain.Id, RequestReader.ReaderOf(context), new DivergenceRequest(asked, DivergencesScreen.Size), context.RequestAborted),
            [nameof(DivergencesScreen.InForce)] = domain is null ? null : desk.InForce(domain.Id),
            [nameof(DivergencesScreen.At)] = desk.Time.GetUtcNow(),
            // The address alone proves nothing: typed, or of another person, it says nothing.
            [nameof(DivergencesScreen.Recorded)] = opened?.HasResolved(query[RecordedMark], RequestReader.ReaderOf(context)) == true,
        };
        return ScreenResult.Of(context, typeof(DivergencesScreen), DivergencesScreen.Title, screen);
    }

    private static Task<IResult> PageAsync(long id, HttpContext context, [FromServices] DivergenceDesk? desk) => ReachingAsync(
        id, context, desk, reached => Task.FromResult<IResult>(Shown(context, reached, new Page(MaterialBlocks.BlockOf(reached.Outline.Parts, reached.Read.Open.ItemId)))));

    private static async Task<IResult> PostAsync(long id, HttpContext context, [FromServices] DivergenceDesk? desk, [FromServices] OpenedForms? opened)
    {
        if (await RequestReader.FormAsync(context) is not { } form)
        {
            return ScreenResult.NotFound(context);
        }

        return await ReachingAsync(id, context, desk, reached => string.Equals(form[MaterialText.ActKey], DivergenceScreen.RecordAct, StringComparison.Ordinal)
            ? RecordAsync(context, reached, form, opened)
            : ReadingAsync(context, reached, form, opened));
    }

    private static async Task<IResult> ReachingAsync(long id, HttpContext context, DivergenceDesk? desk, Func<Reached, Task<IResult>> step)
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

        if (await desk.Divergences.ReadAsync(domain, id, reader, context.RequestAborted) is not { } read
            || await desk.OutlineAsync(reader, domain, read.Open.ItemId, context.RequestAborted) is not { } outline)
        {
            return await NotReachedAsync(context);
        }

        return await step(await CountedAsync(context, new Reached(desk, (domain, reader, id), read, outline)));
    }

    private static async Task<IResult> NotReachedAsync(HttpContext context)
    {
        await ScreenGate.RefusedAsync(context, AccessRefusal.NotReached);
        return ScreenResult.NotFound(context);
    }

    private static async Task<IResult> RecordAsync(HttpContext context, Reached reached, IFormCollection form, OpenedForms? opened)
    {
        var page = new Page(BlockIn(form, reached));
        if (reached.Read.Resolved)
        {
            return Shown(context, reached, page, StatusCodes.Status409Conflict);
        }

        var (given, asked) = DivergenceAnswer.Of(form, reached.Of);
        page = page with { Given = given };
        if (asked is null)
        {
            return Shown(context, reached, page, StatusCodes.Status400BadRequest);
        }

        var result = await reached.Desk.Divergences.ResolveAsync(asked, context.RequestAborted);
        return result.Outcome switch
        {
            ResolutionOutcome.Resolved => PageRedirect.Of(context, $"{ScreenPaths.Divergences}?{RecordedMark}={opened?.Resolved(reached.Of.Reader, reached.Of.Domain)}"),
            ResolutionOutcome.AlreadyResolved => Shown(context, reached with { Read = reached.Read with { Readings = [] } }, page, StatusCodes.Status409Conflict),
            ResolutionOutcome.MotiveNotListed => Shown(
                context, reached, page with { Given = given with { MotiveError = DivergenceScreen.MotiveMissing } }, StatusCodes.Status400BadRequest),
            ResolutionOutcome.NotRecorded => Shown(context, reached, page with { Given = given with { Unrecorded = true } }, StatusCodes.Status503ServiceUnavailable),
            _ => await NotReachedAsync(context),
        };
    }

    // The posts of the person on the material go one at a time: of two of the same page at once, the second finds the readings of the first, answers 409 and reads nothing.
    private static Task<IResult> ReadingAsync(HttpContext context, Reached reached, IFormCollection form, OpenedForms? opened)
    {
        return opened is null ? StepAsync() : opened.ReadingAsync(reached.Of.Reader, reached.Outline.BatchId, StepAsync);
        async Task<IResult> StepAsync()
        {
            var current = await CountedAsync(context, reached);
            var page = new Page(BlockIn(form, reached));
            var seen = long.TryParse(form[MaterialText.SeenKey], NumberStyles.None, CultureInfo.InvariantCulture, out var readings) && readings == current.Readings;
            return seen ? await OpenedAsync(context, current, page) : Shown(context, current, page with { Repeated = true }, StatusCodes.Status409Conflict);
        }
    }

    private static async Task<IResult> OpenedAsync(HttpContext context, Reached reached, Page page)
    {
        var (domain, reader, id) = reached.Of;
        var asked = MaterialBlocks.In(reached.Outline.Parts, page.Block).Where(part => !part.Emptied).Select(part => part.ItemId);
        var read = await reached.Desk.OpenAsync(reader, domain, [.. asked], context.RequestAborted);
        switch (read?.Outcome)
        {
            case null or ContentReadOutcome.NotRecorded or ContentReadOutcome.KeyLossDeclared or ContentReadOutcome.LabelMissing:
                return ScreenResult.Unavailable(context);
            case ContentReadOutcome.WithoutGrant:
                return ScreenResult.WithoutGrant(context);
            case ContentReadOutcome.NotFound:
                return ScreenResult.NotFound(context);
            case ContentReadOutcome.Read:
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(reached), read.Outcome, "The reading of the block ended in a way the screen does not answer.");
        }

        // Read again after the text: a span that went stale in between is then never shown over words it was not marked on.
        return await reached.Desk.Divergences.ReadAsync(domain, id, reader, context.RequestAborted) is { } after
            ? Shown(context, await CountedAsync(context, reached with { Read = after }), page with { Texts = read.Items.ToDictionary(item => item.RowId), Term = read.Term })
            : await NotReachedAsync(context);
    }

    private static async Task<Reached> CountedAsync(HttpContext context, Reached reached)
    {
        long[] items = [.. reached.Outline.Parts.Select(part => part.ItemId)];
        return reached with { Readings = await reached.Desk.ReadingsAsync(reached.Of.Reader, reached.Of.Domain, (items, reached.Read.Open.ItemId), context.RequestAborted) };
    }

    private static int BlockIn(IFormCollection form, Reached reached)
    {
        var parts = reached.Outline.Parts;
        return int.TryParse(form[MaterialText.BlockKey], NumberStyles.None, CultureInfo.InvariantCulture, out var block) && block >= 1 && block <= MaterialBlocks.CountOf(parts.Count)
            ? block
            : MaterialBlocks.BlockOf(parts, reached.Read.Open.ItemId);
    }

    private static RazorComponentResult<ScreenFrame> Shown(HttpContext context, Reached reached, Page page, int status = StatusCodes.Status200OK)
    {
        var screen = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(DivergenceScreen.Read)] = reached.Read,
            [nameof(DivergenceScreen.Parts)] = reached.Outline.Parts,
            [nameof(DivergenceScreen.InForce)] = reached.Desk.InForce(reached.Of.Domain),
            [nameof(DivergenceScreen.Readings)] = reached.Readings,
            [nameof(DivergenceScreen.Block)] = page.Block,
            [nameof(DivergenceScreen.Texts)] = page.Texts,
            [nameof(DivergenceScreen.Term)] = page.Term,
            [nameof(DivergenceScreen.Repeated)] = page.Repeated,
            [nameof(DivergenceScreen.Sent)] = page.Given,
            [nameof(DivergenceScreen.Concurrent)] = status == StatusCodes.Status409Conflict && reached.Read.Resolved,
        };
        var answer = ScreenResult.Of(context, typeof(DivergenceScreen), DivergenceTexts.ItemOf(reached.Read.Open.ItemId), screen);
        answer.StatusCode = status;
        return answer;
    }

    // The divergence the person reached, the outline of the material of its item and how many times they opened its texts.
    private sealed record Reached(DivergenceDesk Desk, (int Domain, long Reader, long Divergence) Of, BlindDivergence Read, MaterialOutline Outline)
    {
        public long Readings { get; init; }
    }

    // What one answer shows beside it: the block, the texts a post opened, and the form given back.
    private sealed record Page(int Block)
    {
        public IReadOnlyDictionary<long, ContentReadResult>? Texts { get; init; }

        public string? Term { get; init; }

        public bool Repeated { get; init; }

        public DivergenceScreen.Given Given { get; init; } = new(null, null);
    }
}
