using System.Globalization;
using Core.Host.Screens;
using Core.Persistence.Content.Criteria;
using Core.Persistence.People;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The form where the curation records a decision of criterion, and its POST, which either comes back by its address saying it was recorded or gives the form back with what to fix, as typed.
/// Nothing here changes a decision: one that no longer fits is replaced by another.
/// </summary>
internal static class CriteriaScreensEndpoint
{
    // The mark in the address of a decision just recorded, so that a reload never posts it again.
    private const string RecordedMark = "registrada";

    // The mark of a decision sent again with the same text, which wrote nothing.
    private const string AlreadyRecordedMark = "ja-registrada";

    private const int Place = 29;

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        _ = endpoints.MapGet(ScreenPaths.Criteria, FormAsync).WithMetadata(ScreenAccess.Of(CriterionScreen.Title, Place, PersonFunctions.Curation));
        _ = endpoints.MapPost(ScreenPaths.Criteria, RecordAsync).WithMetadata(ScreenAccess.WithoutEntry(PersonFunctions.Curation));
    }

    private static Task<IResult> FormAsync(HttpContext context, [FromServices] CodebookDesk? desk) => ActingAsync(context, desk, async acting =>
        await acting.Desk.ReadCriteriaAsync(acting.Author, acting.Domain.Id, context.RequestAborted) is { } decisions
            ? Asking(context, (decisions, FreeTextFindings.View.Clean), new CriterionDraft(null, null, null), CriterionScreen.Problem.None)
            : ScreenResult.Unavailable(context));

    private static Task<IResult> RecordAsync(HttpContext context, [FromServices] CodebookDesk? desk, [FromServices] FreeTextCheck texts) => ActingAsync(context, desk, async acting =>
    {
        var form = await RequestReader.FormAsync(context) ?? FormCollection.Empty;
        var draft = DraftOf(form);
        var check = draft.IsComplete ? await texts.OfAsync(form, CriterionScreen.Texts, context.RequestAborted) : FreeTextFindings.View.Clean;
        var outcome = check is { Allows: true }
            ? await acting.Desk.RecordAsync(acting.Domain.Id, acting.Author, draft with { Confirmed = check.Confirmed }, context.RequestAborted)
            : null;
        if (outcome is CriterionOutcome.Recorded or CriterionOutcome.AlreadyRecorded)
        {
            return PageRedirect.Of(context, $"{ScreenPaths.Criteria}?{(outcome is CriterionOutcome.Recorded ? RecordedMark : AlreadyRecordedMark)}");
        }

        // Who left the curation after the gate gets the form as typed, with no decision of the domain read for them.
        if (outcome is CriterionOutcome.NotCuration)
        {
            return Asking(context, ([], FreeTextFindings.View.Clean), draft, CriterionScreen.Problem.NotCuration);
        }

        var decisions = await acting.Desk.ReadCriteriaAsync(acting.Author, acting.Domain.Id, context.RequestAborted);
        return Asking(
            context, (decisions ?? [], check ?? FreeTextFindings.View.Clean), draft, decisions is null ? CriterionScreen.Problem.NotRecorded : ProblemOf(check, outcome));
    });

    private static CriterionScreen.Problem ProblemOf(FreeTextFindings.View? check, CriterionOutcome? outcome) => (check, outcome) switch
    {
        (null, _) => CriterionScreen.Problem.NotChecked,
        ({ Allows: false }, _) => CriterionScreen.Problem.Unconfirmed,
        (_, null) => CriterionScreen.Problem.NotRecorded,
        (_, CriterionOutcome.NotInForce) => CriterionScreen.Problem.NotInForce,
        _ => CriterionScreen.Problem.Incomplete,
    };

    private static CriterionDraft DraftOf(IFormCollection form) =>
        new(form[CriterionScreen.QuestionField], form[CriterionScreen.DecisionField], form[CriterionScreen.ReasonField])
        {
            Replaces = ReplacedIn(form[CriterionScreen.ReplacesField]),
        };

    /// <summary>The number of what is replaced, as the form sent it, or none; what is not a number names nothing recorded, and is refused as not in force.</summary>
    internal static long? ReplacedIn(string? typed)
    {
        if (string.IsNullOrEmpty(typed))
        {
            return null;
        }

        return long.TryParse(typed, NumberStyles.None, CultureInfo.InvariantCulture, out var replaced) ? replaced : 0;
    }

    private static RazorComponentResult<ScreenFrame> Asking(
        HttpContext context, (IReadOnlyList<CriterionDecision> Decisions, FreeTextFindings.View Check) read, CriterionDraft draft, CriterionScreen.Problem problem)
    {
        var page = ScreenResult.Of(context, typeof(CriterionScreen), CriterionScreen.Title, new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(CriterionScreen.Draft)] = draft,
            [nameof(CriterionScreen.Refused)] = problem,
            [nameof(CriterionScreen.InForce)] = read.Decisions.Where(decision => decision.ReplacedBy is null).ToList(),
            [nameof(CriterionScreen.Check)] = read.Check,
            [nameof(CriterionScreen.Recorded)] = HttpMethods.IsGet(context.Request.Method) && context.Request.Query.ContainsKey(RecordedMark),
            [nameof(CriterionScreen.AlreadyRecorded)] = HttpMethods.IsGet(context.Request.Method) && context.Request.Query.ContainsKey(AlreadyRecordedMark),
        });
        page.StatusCode = problem switch
        {
            CriterionScreen.Problem.NotRecorded or CriterionScreen.Problem.NotChecked => StatusCodes.Status503ServiceUnavailable,
            CriterionScreen.Problem.NotCuration => StatusCodes.Status403Forbidden,
            _ => StatusCodes.Status200OK,
        };
        return page;
    }

    /// <summary>The step, with who records and where; without a database, a session or a domain of work, the answer that says so.</summary>
    internal static async Task<IResult> ActingAsync(HttpContext context, CodebookDesk? desk, Func<Acting, Task<IResult>> step)
    {
        if (desk is null)
        {
            return ScreenResult.Unavailable(context);
        }

        return RequestReader.SessionOf(context) is { } author && await ActiveDomain.OfAsync(context, desk.DomainIdOfAsync) is { } domain
            ? await step(new Acting(desk, domain, author))
            : ScreenResult.NotFound(context);
    }

    /// <summary>The person of the curation who records, and the domain and the desk it is recorded with.</summary>
    internal sealed record Acting(CodebookDesk Desk, ActiveDomain Domain, long Author);
}
