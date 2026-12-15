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

    private const int Place = 29;

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        _ = endpoints.MapGet(ScreenPaths.Criteria, FormAsync).WithMetadata(ScreenAccess.Of(CriterionScreen.Title, Place, PersonFunctions.Curation));
        _ = endpoints.MapPost(ScreenPaths.Criteria, RecordAsync).WithMetadata(ScreenAccess.WithoutEntry(PersonFunctions.Curation));
    }

    private static Task<IResult> FormAsync(HttpContext context, [FromServices] CriteriaDesk? desk) => ActingAsync(context, desk, async acting =>
        await acting.ReadAsync(context.RequestAborted) is { } decisions
            ? Asking(context, decisions, new CriterionDraft(null, null, null), CriterionScreen.Problem.None)
            : ScreenResult.Unavailable(context));

    private static Task<IResult> RecordAsync(HttpContext context, [FromServices] CriteriaDesk? desk) => ActingAsync(context, desk, async acting =>
    {
        var draft = DraftOf(await RequestReader.FormAsync(context) ?? FormCollection.Empty);
        var outcome = await acting.Desk.RecordAsync(acting.Domain.Id, acting.Person, draft, context.RequestAborted);
        if (outcome is CriterionOutcome.Recorded)
        {
            return PageRedirect.Of(context, $"{ScreenPaths.Criteria}?{RecordedMark}");
        }

        // The gate lets only the curation through: one whose function changed since answers as a route that is not there.
        if (outcome is CriterionOutcome.NotCuration)
        {
            return ScreenResult.NotFound(context);
        }

        var decisions = await acting.ReadAsync(context.RequestAborted);
        return Asking(context, decisions ?? [], draft, decisions is null ? CriterionScreen.Problem.NotRecorded : ProblemOf(outcome));
    });

    private static CriterionScreen.Problem ProblemOf(CriterionOutcome? outcome) => outcome switch
    {
        null => CriterionScreen.Problem.NotRecorded,
        CriterionOutcome.NotInForce => CriterionScreen.Problem.NotInForce,
        _ => CriterionScreen.Problem.Incomplete,
    };

    private static CriterionDraft DraftOf(IFormCollection form) =>
        new(form[CriterionScreen.QuestionField], form[CriterionScreen.DecisionField], form[CriterionScreen.ReasonField])
        {
            Replaces = form[CriterionScreen.ReplacesField].ToString() is { Length: > 0 } typed ? NumberIn(typed) : null,
        };

    // What is not the number of a decision names none of them, and is refused as a decision not in force.
    private static long NumberIn(string typed) => long.TryParse(typed, NumberStyles.None, CultureInfo.InvariantCulture, out var replaced) ? replaced : 0;

    private static RazorComponentResult<ScreenFrame> Asking(
        HttpContext context, IReadOnlyList<CriterionDecision> decisions, CriterionDraft draft, CriterionScreen.Problem problem)
    {
        var page = ScreenResult.Of(context, typeof(CriterionScreen), CriterionScreen.Title, new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(CriterionScreen.Draft)] = draft,
            [nameof(CriterionScreen.Refused)] = problem,
            [nameof(CriterionScreen.InForce)] = decisions.Where(decision => decision.ReplacedBy is null).ToList(),
            [nameof(CriterionScreen.Recorded)] = HttpMethods.IsGet(context.Request.Method) && context.Request.Query.ContainsKey(RecordedMark),
        });
        page.StatusCode = problem == CriterionScreen.Problem.NotRecorded ? StatusCodes.Status503ServiceUnavailable : StatusCodes.Status200OK;
        return page;
    }

    private static async Task<IResult> ActingAsync(HttpContext context, CriteriaDesk? desk, Func<Acting, Task<IResult>> step)
    {
        if (desk is null)
        {
            return ScreenResult.Unavailable(context);
        }

        return RequestReader.SessionOf(context) is { } person && await ActiveDomain.OfAsync(context, desk.DomainIdOfAsync) is { } domain
            ? await step(new Acting(desk, domain, person))
            : ScreenResult.NotFound(context);
    }

    private sealed record Acting(CriteriaDesk Desk, ActiveDomain Domain, long Person)
    {
        internal Task<IReadOnlyList<CriterionDecision>?> ReadAsync(CancellationToken cancellationToken) => Desk.ReadAsync(Person, Domain.Id, cancellationToken);
    }
}
