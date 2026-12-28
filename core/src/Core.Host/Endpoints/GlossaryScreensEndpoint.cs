using Core.Boundary.Text;
using Core.Host.Screens;
using Core.Persistence.Content.Glossary;
using Core.Persistence.People;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The form where the curation records an entry of the glossary, and its POST, which either comes back by its address saying it was recorded or gives the form back with what to fix, as typed.
/// Nothing here changes an entry: one that no longer fits is replaced by another. Under the form stand the doubts of who annotates, and an entry written from one of them closes it.
/// What the screens that show the glossary ask of it is answered here too.
/// </summary>
internal static class GlossaryScreensEndpoint
{
    // The mark in the address of an entry just recorded, so that a reload never posts it again.
    internal const string RecordedMark = "registrado";

    // The mark of an entry sent again with the same text, which wrote nothing.
    internal const string AlreadyRecordedMark = "ja-registrado";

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
        var searched = TextOpening.Of((await RequestReader.FormAsync(context))?[GlossaryList.TermKey].ToString().Trim() ?? string.Empty, LongestSearch);
        var term = searched.Length == 0 ? null : searched;
        return new GlossaryList.View(entries, context.Request.Query.ContainsKey(GlossaryList.ReplacedKey), term)
        {
            TellsWithheld = IsReachedBy(context),
            CheckStopped = context.RequestServices.GetService<GlossaryCheckStops>()?.IsStopped(domainId) is true,
        };
    }

    private static Task<IResult> FormAsync(HttpContext context, [FromServices] CodebookDesk? desk) => CriteriaScreensEndpoint.ActingAsync(context, desk, async acting =>
    {
        if (await acting.Desk.ReadGlossaryAsync(acting.Author, acting.Domain.Id, context.RequestAborted) is not { } entries)
        {
            return ScreenResult.Unavailable(context);
        }

        var doubts = await DoubtsAsync(context, acting, context.Request.Query[DoubtList.DoubtKey]);
        var asked = CriteriaScreensEndpoint.ReplacedIn(context.Request.Query[GlossaryCheckMark.ExchangeKey]);
        if (entries.FirstOrDefault(entry => entry.Id == asked && entry.Check.State == GlossaryEntryState.Refused) is { } refused)
        {
            return Exchanging(context, (entries, doubts, FreeTextFindings.View.Clean), refused);
        }

        return Asking(context, (entries, doubts, FreeTextFindings.View.Clean), new GlossaryDraft(doubts.Answering?.Term, null, null, null), GlossaryEntryScreen.Problem.None);
    });

    // The form with the texts of an entry the check refused, for another example. The doubt the entry had answered is open again, and goes with the form by its term.
    private static RazorComponentResult<ScreenFrame> Exchanging(
        HttpContext context, (IReadOnlyList<GlossaryEntry> Entries, DoubtList.View Doubts, FreeTextFindings.View Check) read, GlossaryEntry refused)
    {
        var doubt = read.Doubts.Open?.FirstOrDefault(open => string.Equals(open.Term, refused.Term, StringComparison.OrdinalIgnoreCase));
        var draft = new GlossaryDraft(refused.Term, refused.Meaning, refused.Context, refused.Example)
        {
            CommonMeaning = refused.CommonMeaning,
            Distinction = refused.Distinction,
            Replaces = refused.Replaces?.Id,
        };
        return Asking(
            context,
            read with { Doubts = read.Doubts with { Asked = read.Doubts.Asked ?? doubt?.Records[0].Id } },
            draft,
            refused.Check.FoundTheExample ? GlossaryEntryScreen.Problem.ExampleInTheMaterial : GlossaryEntryScreen.Problem.None,
            exchanged: true);
    }

    private static Task<IResult> RecordAsync(HttpContext context, [FromServices] CodebookDesk? desk, [FromServices] FreeTextCheck texts) => CriteriaScreensEndpoint.ActingAsync(context, desk, async acting =>
    {
        var form = await RequestReader.FormAsync(context) ?? FormCollection.Empty;
        var doubts = await DoubtsAsync(context, acting, form[DoubtList.DoubtKey]);
        var draft = DraftOf(form) with { Answers = AnswersOf(doubts) };

        // Without the doubts read, the entry would be recorded and the doubt it answers left open.
        var unread = doubts is { Asked: not null, Open: null };
        var check = draft.IsComplete && !unread
            ? await texts.OfAsync(form, GlossaryEntryScreen.Texts, context.RequestAborted)
            : FreeTextFindings.View.Clean;
        var recording = check is { Allows: true } && !unread
            ? await acting.Desk.RecordAsync(acting.Domain.Id, acting.Author, draft with { Confirmed = check.Confirmed }, context.RequestAborted)
            : null;
        if (recording?.Outcome is GlossaryOutcome.Recorded or GlossaryOutcome.AlreadyRecorded)
        {
            return ProvenNotice.Redirect(context, ScreenPaths.Glossary, recording?.Outcome is GlossaryOutcome.Recorded ? RecordedMark : AlreadyRecordedMark);
        }

        // Who left the curation after the gate gets the form as typed, with no entry nor doubt of the domain shown to them.
        if (recording?.Outcome is GlossaryOutcome.NotCuration)
        {
            return Asking(context, ([], doubts with { Open = null }, FreeTextFindings.View.Clean), draft, GlossaryEntryScreen.Problem.NotCuration);
        }

        if (recording?.Outcome is GlossaryOutcome.DoubtNotOpen)
        {
            doubts = await DoubtsAsync(context, acting, form[DoubtList.DoubtKey]);
        }

        var entries = await acting.Desk.ReadGlossaryAsync(acting.Author, acting.Domain.Id, context.RequestAborted);
        var problem = entries is null ? GlossaryEntryScreen.Problem.NotRecorded : ProblemOf(check, recording?.Outcome);
        return Asking(context, (entries ?? [], doubts, check ?? FreeTextFindings.View.Clean), draft, problem);
    });

    private static async Task<DoubtList.View> DoubtsAsync(HttpContext context, CriteriaScreensEndpoint.Acting acting, string? asked) => new(
        await acting.Desk.ReadDoubtsAsync(acting.Author, acting.Domain.Id, context.RequestAborted), CriteriaScreensEndpoint.ReplacedIn(asked));

    // A doubt that is not open any more goes by its number alone, and the recording refuses it.
    private static IReadOnlyList<long> AnswersOf(DoubtList.View doubts) => doubts switch
    {
        { Answering: { } answering } => [.. answering.Records.Select(record => record.Id)],
        { Asked: { } asked } => [asked],
        _ => [],
    };

    private static GlossaryEntryScreen.Problem ProblemOf(FreeTextFindings.View? check, GlossaryOutcome? outcome) => (check, outcome) switch
    {
        (null, _) => GlossaryEntryScreen.Problem.NotChecked,
        ({ Allows: false }, _) => GlossaryEntryScreen.Problem.Unconfirmed,
        (_, null) => GlossaryEntryScreen.Problem.NotRecorded,
        (_, GlossaryOutcome.NotInForce) => GlossaryEntryScreen.Problem.NotInForce,
        (_, GlossaryOutcome.DoubtNotOpen) => GlossaryEntryScreen.Problem.DoubtNotOpen,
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
        HttpContext context,
        (IReadOnlyList<GlossaryEntry> Entries, DoubtList.View Doubts, FreeTextFindings.View Check) read,
        GlossaryDraft draft,
        GlossaryEntryScreen.Problem problem,
        bool exchanged = false)
    {
        var page = ScreenResult.Of(context, typeof(GlossaryEntryScreen), GlossaryEntryScreen.Title, new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(GlossaryEntryScreen.Draft)] = draft,
            [nameof(GlossaryEntryScreen.Refused)] = problem,
            [nameof(GlossaryEntryScreen.Exchanged)] = exchanged,
            [nameof(GlossaryEntryScreen.InForce)] = read.Entries.Where(entry => entry is { IsInForce: true, ChangeInCheck: false }).ToList(),
            [nameof(GlossaryEntryScreen.Doubts)] = read.Doubts,
            [nameof(GlossaryEntryScreen.Check)] = read.Check,
            [nameof(GlossaryEntryScreen.Recorded)] = ProvenNotice.IsShown(context, ScreenPaths.Glossary, RecordedMark),
            [nameof(GlossaryEntryScreen.AlreadyRecorded)] = ProvenNotice.IsShown(context, ScreenPaths.Glossary, AlreadyRecordedMark),
        });
        page.StatusCode = problem switch
        {
            GlossaryEntryScreen.Problem.NotRecorded or GlossaryEntryScreen.Problem.NotChecked => StatusCodes.Status503ServiceUnavailable,
            GlossaryEntryScreen.Problem.NotCuration => StatusCodes.Status403Forbidden,
            _ => StatusCodes.Status200OK,
        };
        return page;
    }
}
