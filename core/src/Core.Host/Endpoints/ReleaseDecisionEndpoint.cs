using Core.Host.Releasing;
using Core.Host.Screens;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Content.Reading;
using Core.Persistence.People;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// A request to export as it stands, and the two confirmations of who decides on it. The set is selected again at each step and held against the one asked for. Whoever asked, and any request
/// already decided, is led to the page of the request, which never opens who receives it to them.
/// </summary>
internal static class ReleaseDecisionEndpoint
{
    /// <summary>The mark in the address of a request just decided, which the page confirms only when the request stands so.</summary>
    internal const string Decided = "decidido";

    /// <summary>The field of why a request is refused.</summary>
    internal const string ReasonField = "motivo";

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        var access = ScreenAccess.WithoutEntry(PersonFunctions.Curation);
        _ = endpoints.MapGet(ScreenPaths.ReleaseDecision, ShowAsync).WithMetadata(access);
        foreach (var (route, refuses) in new[] { (ScreenPaths.ReleaseApprove, false), (ScreenPaths.ReleaseRefuse, true) })
        {
            _ = endpoints.MapGet(route, (HttpContext context, long id, [FromServices] ReleaseDesk? desk) => DecidingAsync(context, desk, id, step => ConfirmAsync(step, refuses))).WithMetadata(access);
            _ = endpoints.MapPost(route, (HttpContext context, long id, [FromServices] ReleaseDesk? desk) => DecidingAsync(context, desk, id, step => DecideAsync(step, refuses))).WithMetadata(access);
        }
    }

    private static Task<IResult> ShowAsync(HttpContext context, long id, [FromServices] ReleaseDesk? desk) => WithAsync(context, desk, id, async step =>
        await PageAsync(step, step.IsToDecide ? await step.Desk.PartiesAsync(step.Act, id, context.RequestAborted) : null));

    /// <summary>The confirmation: of an approval, only when the request can be approved, with who receives it opened again; of a refusal, at any moment.</summary>
    private static async Task<IResult> ConfirmAsync(Step step, bool refuses)
    {
        if (refuses)
        {
            return await ConfirmationAsync(step);
        }

        if (!(await step.MeasuredAsync()).CanBeApproved)
        {
            return step.ToThePage();
        }

        var parties = await step.Desk.PartiesAsync(step.Act, step.Request.Id, step.Context.RequestAborted);
        return parties.Outcome == ContentReadOutcome.Read ? await ConfirmationAsync(step, parties) : await PageAsync(step, parties);
    }

    /// <summary>
    /// Refuses for a reason of the list, or selects the set again and approves it only as it was asked for, and leads to the page of the request, which tells the decision, the one that came first or
    /// what stops it.
    /// </summary>
    private static async Task<IResult> DecideAsync(Step step, bool refuses)
    {
        var (decisions, stopped) = (step.Desk.Decisions, step.Context.RequestAborted);
        CampaignResult result;
        if (refuses)
        {
            var typed = (await RequestReader.FormAsync(step.Context) ?? FormCollection.Empty)[ReasonField].ToString();
            if (Enum.GetValues<ExportRefusalReason>().Where(reason => string.Equals(reason.ToString(), typed, StringComparison.Ordinal)).ToArray() is not [var chosen])
            {
                return await ConfirmationAsync(step, isMissing: true);
            }

            result = await decisions.RefuseAsync(step.Act, step.Request.Id, chosen, stopped);
        }
        else if (await step.MeasuredAsync() is { CanBeApproved: true } decision)
        {
            result = await decisions.ApproveAsync(step.Act, step.Request.Id, decision.Now!.Selection.Digest!, stopped);
        }
        else
        {
            return step.ToThePage();
        }

        return result.Outcome switch
        {
            CampaignOutcome.Done => PageRedirect.Of(step.Context, $"{step.Address}?{Decided}"),
            CampaignOutcome.NotCuration or CampaignOutcome.RequestUnknown => ScreenResult.NotFound(step.Context),
            CampaignOutcome.NotRecorded => await PageAsync(step, new ExportParties(ContentReadOutcome.NotRecorded)),
            _ => step.ToThePage()
        };
    }

    private static async Task<RazorComponentResult<ScreenFrame>> ConfirmationAsync(Step step, ExportParties? parties = null, bool isMissing = false)
    {
        var page = ScreenResult.Of(step.Context, typeof(ReleaseConfirmScreen), ReleaseConfirmScreen.TitleOf(step.Request.Id, parties is null), new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(ReleaseConfirmScreen.Request)] = step.Request,
            [nameof(ReleaseConfirmScreen.Parties)] = parties,
            [nameof(ReleaseConfirmScreen.IsMissing)] = isMissing,
            [nameof(ReleaseConfirmScreen.IsTampered)] = await step.IsTamperedAsync()
        });
        page.StatusCode = isMissing ? StatusCodes.Status400BadRequest : StatusCodes.Status200OK;
        return page;
    }

    private static async Task<IResult> PageAsync(Step step, ExportParties? parties)
    {
        var (context, request) = (step.Context, step.Request);
        if (parties?.Outcome == ContentReadOutcome.NotFound)
        {
            return ScreenResult.NotFound(context);
        }

        var isMeasured = step.IsToDecide || request.Standing == ExportRequestStanding.Approved;
        var page = ScreenResult.Of(context, typeof(ReleaseDecisionScreen), ReleaseDecisionScreen.TitleOf(request, step.IsToDecide), new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(ReleaseDecisionScreen.Decision)] = isMeasured ? await step.MeasuredAsync() : new ReleaseDecision(request, null),
            [nameof(ReleaseDecisionScreen.Parties)] = parties,
            [nameof(ReleaseDecisionScreen.Requester)] = await step.Desk.NameOfAsync(request.RequestedBy, context.RequestAborted),
            [nameof(ReleaseDecisionScreen.IsOwn)] = step.IsOwn,
            [nameof(ReleaseDecisionScreen.IsJustDecided)] = !step.IsToDecide && context.Request.Query.ContainsKey(Decided),
            [nameof(ReleaseDecisionScreen.IsTampered)] = await step.IsTamperedAsync()
        });
        page.StatusCode = parties is null or { Outcome: ContentReadOutcome.Read } ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable;
        return page;
    }

    /// <summary>The request of the address in the domain of work of who curates it; any other answers as a route that is not there.</summary>
    private static Task<IResult> WithAsync(HttpContext context, ReleaseDesk? desk, long id, Func<Step, Task<IResult>> next) =>
        ReleaseScreensEndpoint.ActingAsync(context, desk, async (acting, act) => await acting.RequestAsync(act, id, context.RequestAborted) is { } request
            ? await next(new Step(context, acting, act, request))
            : ScreenResult.NotFound(context));

    /// <summary>The same, only for a request the person may decide; any other leads to its page.</summary>
    private static Task<IResult> DecidingAsync(HttpContext context, ReleaseDesk? desk, long id, Func<Step, Task<IResult>> next) =>
        WithAsync(context, desk, id, step => step.IsToDecide ? next(step) : Task.FromResult(step.ToThePage()));

    /// <summary>A request read by a person, on the way to a page.</summary>
    private sealed record Step(HttpContext Context, ReleaseDesk Desk, CampaignAct Act, AskedExport Request)
    {
        internal bool IsOwn => Request.RequestedBy == Act.PersonId;

        internal bool IsToDecide => !IsOwn && Request.Standing == ExportRequestStanding.Waiting;

        internal async Task<bool> IsTamperedAsync() => await Desk.Tampering.PendingAsync(Act.DomainId, Context.RequestAborted) is not null;

        internal string Address => ScreenPaths.ReleaseOf(ScreenPaths.ReleaseDecision, Request.Id);

        internal IResult ToThePage() => PageRedirect.Of(Context, Address);

        internal async Task<ReleaseDecision> MeasuredAsync() => new(Request, await Desk.MeasuredAsync(Act.DomainId, Request, Context.RequestAborted));
    }
}
