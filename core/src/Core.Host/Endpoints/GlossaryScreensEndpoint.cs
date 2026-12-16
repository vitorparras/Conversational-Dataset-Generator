using Core.Host.Screens;
using Core.Persistence.Content.Glossary;
using Core.Persistence.People;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The form where the curation records an entry of the glossary, and its POST, which either comes back by its address saying it was recorded or gives the form back with what to fix, as typed.
/// Nothing here changes an entry: one that no longer fits is replaced by another. What the screens that show the glossary ask of it is answered here too.
/// </summary>
internal static class GlossaryScreensEndpoint
{
    // The mark in the address of an entry just recorded, so that a reload never posts it again.
    private const string RecordedMark = "registrado";

    private const int LongestSearch = 200;

    // Out of the menu: the taxonomy leads the curation here, from the section that lists the entries.
    private static readonly ScreenAccess Access = ScreenAccess.Unlisted(PersonFunctions.Curation);

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        _ = endpoints.MapGet(ScreenPaths.Glossary, FormAsync).WithMetadata(Access);
        _ = endpoints.MapPost(ScreenPaths.Glossary, RecordAsync).WithMetadata(Access);
    }

    /// <summary>Whether the person of the request reaches the form that records an entry.</summary>
    internal static bool IsReachedBy(HttpContext context) => context.Features.Get<ScreenReach>() is { } reach && reach.Reaches(Access);

    /// <summary>The glossary of the domain as the request asks it: the mark of the address lists the entries replaced too, and the term searched comes only in a form posted.</summary>
    internal static async Task<GlossaryList.View> ConsultedAsync(HttpContext context, CodebookDesk? desk, int domainId)
    {
        var entries = desk is null ? null : await desk.ReadGlossaryAsync(RequestReader.ReaderOf(context), domainId, context.RequestAborted);
        var searched = (await RequestReader.FormAsync(context))?[GlossaryList.TermKey].ToString().Trim() ?? string.Empty;
        return new GlossaryList.View(
            entries, context.Request.Query.ContainsKey(GlossaryList.ReplacedKey), searched.Length == 0 ? null : searched[..Math.Min(searched.Length, LongestSearch)]);
    }

    private static Task<IResult> FormAsync(HttpContext context, [FromServices] CodebookDesk? desk) => CriteriaScreensEndpoint.ActingAsync(context, desk, async acting =>
        await acting.Desk.ReadGlossaryAsync(acting.Author, acting.Domain.Id, context.RequestAborted) is { } entries
            ? Asking(context, entries, new GlossaryDraft(null, null, null, null), GlossaryEntryScreen.Problem.None)
            : ScreenResult.Unavailable(context));

    private static Task<IResult> RecordAsync(HttpContext context, [FromServices] CodebookDesk? desk) => CriteriaScreensEndpoint.ActingAsync(context, desk, async acting =>
    {
        var draft = DraftOf(await RequestReader.FormAsync(context) ?? FormCollection.Empty);
        var recording = await acting.Desk.RecordAsync(acting.Domain.Id, acting.Author, draft, context.RequestAborted);
        if (recording?.Outcome is GlossaryOutcome.Recorded)
        {
            return PageRedirect.Of(context, $"{ScreenPaths.Glossary}?{RecordedMark}");
        }

        // The gate lets only the curation through: one whose function changed since answers as a route that is not there.
        if (recording?.Outcome is GlossaryOutcome.NotCuration)
        {
            return ScreenResult.NotFound(context);
        }

        var entries = await acting.Desk.ReadGlossaryAsync(acting.Author, acting.Domain.Id, context.RequestAborted);
        return Asking(context, entries ?? [], draft, entries is null ? GlossaryEntryScreen.Problem.NotRecorded : ProblemOf(recording?.Outcome), recording?.Unopened ?? 0);
    });

    private static GlossaryEntryScreen.Problem ProblemOf(GlossaryOutcome? outcome) => outcome switch
    {
        null => GlossaryEntryScreen.Problem.NotRecorded,
        GlossaryOutcome.NotInForce => GlossaryEntryScreen.Problem.NotInForce,
        GlossaryOutcome.ExampleInTheMaterial => GlossaryEntryScreen.Problem.ExampleInTheMaterial,
        GlossaryOutcome.MaterialNotOpened => GlossaryEntryScreen.Problem.MaterialNotOpened,
        _ => GlossaryEntryScreen.Problem.Incomplete,
    };

    private static GlossaryDraft DraftOf(IFormCollection form) => new(
        form[GlossaryEntryScreen.TermField], form[GlossaryEntryScreen.MeaningField], form[GlossaryEntryScreen.ContextField], form[GlossaryEntryScreen.ExampleField])
    {
        CommonMeaning = form[GlossaryEntryScreen.CommonField],
        Distinction = form[GlossaryEntryScreen.DistinctionField],
        Replaces = CriteriaScreensEndpoint.ReplacedIn(form[GlossaryEntryScreen.ReplacesField]),
    };

    private static RazorComponentResult<ScreenFrame> Asking(
        HttpContext context, IReadOnlyList<GlossaryEntry> entries, GlossaryDraft draft, GlossaryEntryScreen.Problem problem, int unopened = 0)
    {
        var page = ScreenResult.Of(context, typeof(GlossaryEntryScreen), GlossaryEntryScreen.Title, new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(GlossaryEntryScreen.Draft)] = draft,
            [nameof(GlossaryEntryScreen.Refused)] = problem,
            [nameof(GlossaryEntryScreen.Unopened)] = unopened,
            [nameof(GlossaryEntryScreen.InForce)] = entries.Where(entry => entry.ReplacedBy is null).ToList(),
            [nameof(GlossaryEntryScreen.Recorded)] = HttpMethods.IsGet(context.Request.Method) && context.Request.Query.ContainsKey(RecordedMark),
        });
        page.StatusCode = problem == GlossaryEntryScreen.Problem.NotRecorded ? StatusCodes.Status503ServiceUnavailable : StatusCodes.Status200OK;
        return page;
    }
}
