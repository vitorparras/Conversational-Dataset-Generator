using System.Globalization;
using Core.Host.Releasing;
using Core.Host.Screens;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.People;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>The screens of the requests to export: the list, and the form that asks for the campaign that closed last, or says everything that stops it.</summary>
internal static class ReleaseScreensEndpoint
{
    private const int Place = 35;

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        _ = endpoints.MapGet(ScreenPaths.Releases, ListAsync).WithMetadata(ScreenAccess.Of(ReleaseListScreen.Title, Place, PersonFunctions.Curation));
        _ = endpoints.MapGet(ScreenPaths.ReleaseNew, ShowAsync).WithMetadata(ScreenAccess.WithoutEntry(PersonFunctions.Curation));
        _ = endpoints.MapPost(ScreenPaths.ReleaseNew, AskAsync).WithMetadata(ScreenAccess.WithoutEntry(PersonFunctions.Curation));
        ReleaseDecisionEndpoint.Map(endpoints);
        ReleaseProductionEndpoint.Map(endpoints);
    }

    private static Task<IResult> ListAsync(HttpContext context, [FromServices] ReleaseDesk? desk) => ActingAsync(context, desk, async (acting, act) =>
    {
        var query = context.Request.Query;
        var page = int.TryParse(query[ReleaseListScreen.PageKey], NumberStyles.None, CultureInfo.InvariantCulture, out var asked) && asked > 0 ? asked : 1;
        return ScreenResult.Of(context, typeof(ReleaseListScreen), ReleaseListScreen.Title, new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(ReleaseListScreen.Found)] = await acting.RequestsAsync(act, page, context.RequestAborted),
            [nameof(ReleaseListScreen.ToDecide)] = await acting.ToDecideAsync(act, context.RequestAborted),
            [nameof(ReleaseListScreen.Actor)] = act.PersonId,
            [nameof(ReleaseListScreen.Page)] = page,
            [nameof(ReleaseListScreen.Sent)] = query.ContainsKey(ReleaseListScreen.SentKey)
        });
    });

    private static Task<IResult> ShowAsync(HttpContext context, [FromServices] ReleaseDesk? desk) =>
        ActingAsync(context, desk, async (acting, act) => Showing(context, await acting.ReadAsync(act.DomainId, asked: null, context.RequestAborted)));

    /// <summary>Measures again by what was chosen, whatever the page showed, and keeps the request only when nothing stops it.</summary>
    private static Task<IResult> AskAsync(HttpContext context, [FromServices] ReleaseDesk? desk) => ActingAsync(context, desk, async (acting, act) =>
    {
        var asked = ReleaseAsked.Of(await RequestReader.FormAsync(context) ?? FormCollection.Empty);
        var view = await acting.ReadAsync(act.DomainId, asked, context.RequestAborted);
        if (view is null || !view.Takes(asked))
        {
            return Showing(context, view, asked);
        }

        return (await acting.AskAsync(act, view, asked, context.RequestAborted))?.Outcome switch
        {
            CampaignOutcome.Done => PageRedirect.Of(context, $"{ScreenPaths.Releases}?{ReleaseListScreen.SentKey}"),
            CampaignOutcome.NotCuration => ScreenResult.NotFound(context),
            _ => Showing(context, view, asked, StatusCodes.Status503ServiceUnavailable)
        };
    });

    private static RazorComponentResult<ScreenFrame> Showing(HttpContext context, ReleaseView? view, ReleaseAsked? asked = null, int status = StatusCodes.Status200OK)
    {
        var page = ScreenResult.Of(context, typeof(ReleaseRequestScreen), ReleaseRequestScreen.Title, new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(ReleaseRequestScreen.View)] = view,
            [nameof(ReleaseRequestScreen.Asked)] = asked,
            [nameof(ReleaseRequestScreen.NotRecorded)] = status != StatusCodes.Status200OK
        });
        page.StatusCode = status;
        return page;
    }

    /// <summary>The act of who entered in the domain of work; no domain granted answers as a route that is not there.</summary>
    internal static async Task<IResult> ActingAsync(HttpContext context, ReleaseDesk? desk, Func<ReleaseDesk, CampaignAct, Task<IResult>> step)
    {
        if (desk is null)
        {
            return ScreenResult.Unavailable(context);
        }

        return RequestReader.SessionOf(context) is { } person && await ActiveDomain.OfAsync(context, desk.DomainIdOfAsync) is { } domain
            ? await step(desk, new CampaignAct(domain.Id, person))
            : ScreenResult.NotFound(context);
    }
}
