using System.Globalization;
using Core.Host.Releasing;
using Core.Host.Screens;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Content.Reading;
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
        ReleaseHistoryEndpoint.Map(endpoints);
    }

    private static Task<IResult> ListAsync(HttpContext context, [FromServices] ReleaseDesk? desk) => ActingAsync(context, desk, async (acting, act) =>
    {
        var query = context.Request.Query;
        var page = int.TryParse(query[ReleaseListScreen.PageKey], NumberStyles.None, CultureInfo.InvariantCulture, out var asked) && asked > 0 ? asked : 1;
        var filter = ReleaseFilter.Of(query);
        var found = filter.Problem == EventsScreen.Problem.None ? await acting.RequestsAsync(act, filter.Kept, page, context.RequestAborted) : new ExportPage([], 0);
        var toDecide = filter.IsInUse ? new ExportPage([], 0) : await acting.ToDecideAsync(act, context.RequestAborted);
        return ScreenResult.Of(context, typeof(ReleaseListScreen), ReleaseListScreen.Title, new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(ReleaseListScreen.Found)] = found,
            [nameof(ReleaseListScreen.ToDecide)] = toDecide,
            [nameof(ReleaseListScreen.Filter)] = filter,
            [nameof(ReleaseListScreen.Now)] = await ChangedAsync(acting, act, found.Requests.Concat(toDecide.Requests), context.RequestAborted),
            [nameof(ReleaseListScreen.Actor)] = act.PersonId,
            [nameof(ReleaseListScreen.Page)] = page,
            [nameof(ReleaseListScreen.Sent)] = query.ContainsKey(ReleaseListScreen.SentKey)
        });
    });

    /// <summary>Measures again only the requests that changed, once for those that ask the same.</summary>
    private static async Task<Dictionary<long, ReleaseView?>> ChangedAsync(ReleaseDesk acting, CampaignAct act, IEnumerable<AskedExport> listed, CancellationToken cancellationToken)
    {
        var now = new Dictionary<long, ReleaseView?>();
        foreach (var same in listed.Where(request => request.Check == ExportCheckOutcome.Changed).GroupBy(request => (request.Campaign, request.Condition, request.LeavesOut)))
        {
            var view = await acting.MeasuredAsync(act.DomainId, same.First(), cancellationToken);
            foreach (var request in same)
            {
                now[request.Id] = view;
            }
        }

        return now;
    }

    private static Task<IResult> ShowAsync(HttpContext context, [FromServices] ReleaseDesk? desk) => ActingAsync(context, desk, async (acting, act) =>
        await EndedAsync(context, acting, act) is { } ended
            ? await AgainAsync(context, acting, act, ended)
            : Showing(context, await acting.ReadAsync(act.DomainId, asked: null, context.RequestAborted)));

    /// <summary>The request of the address, when it is of the domain and only another takes its place, its file having left or not; any other gives the empty form and is not told apart.</summary>
    private static async Task<AskedExport?> EndedAsync(HttpContext context, ReleaseDesk acting, CampaignAct act)
    {
        if (!long.TryParse(context.Request.Query[ReleaseAsked.AgainKey], NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            || await acting.RequestAsync(act, id, context.RequestAborted) is not { } request)
        {
            return null;
        }

        var now = request.Standing == ExportRequestStanding.Approved ? await acting.MeasuredAsync(act.DomainId, request, context.RequestAborted) : null;
        return new ReleaseDecision(request, now).IsToAskAgain || request.Handover is not null ? request : null;
    }

    /// <summary>The form filled as it was asked before. Who receives it is opened only to whoever typed it, and only when there is a form to fill, which the choices made before do not take away.</summary>
    private static async Task<IResult> AgainAsync(HttpContext context, ReleaseDesk acting, CampaignAct act, AskedExport ended)
    {
        var asked = new ReleaseAsked { Condition = ended.Condition, LeavesOut = ended.LeavesOut };
        var view = await acting.ReadAsync(act.DomainId, asked, context.RequestAborted);
        if (view is not { CanBeAsked: true })
        {
            var empty = await acting.ReadAsync(act.DomainId, asked: null, context.RequestAborted);
            if (view is null || empty is not { CanBeAsked: true })
            {
                return Showing(context, empty);
            }
        }

        var parties = ended.RequestedBy == act.PersonId ? await acting.PartiesAsync(act, ended.Id, context.RequestAborted) : null;
        if (parties?.Outcome == ContentReadOutcome.NotFound)
        {
            return ScreenResult.NotFound(context);
        }

        var page = ScreenResult.Of(context, typeof(ReleaseRequestScreen), ReleaseRequestScreen.Title, new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(ReleaseRequestScreen.View)] = view,
            [nameof(ReleaseRequestScreen.Asked)] = asked with { Campaign = view.Campaign.Id, Recipient = parties?.Recipient ?? "", Contract = parties?.Contract ?? "" },
            [nameof(ReleaseRequestScreen.IsCopied)] = true,
            [nameof(ReleaseRequestScreen.Parties)] = parties
        });
        page.StatusCode = parties is null or { Outcome: ContentReadOutcome.Read } ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable;
        return page;
    }

    /// <summary>Measures again by what was chosen, whatever the page showed, and keeps the request only when nothing stops it.</summary>
    private static Task<IResult> AskAsync(HttpContext context, [FromServices] ReleaseDesk? desk) => ActingAsync(context, desk, async (acting, act) =>
    {
        var asked = ReleaseAsked.Of(await RequestReader.FormAsync(context) ?? FormCollection.Empty);
        var view = await acting.ReadAsync(act.DomainId, asked, context.RequestAborted);
        if (view is null || !view.Takes(asked))
        {
            return Showing(context, view, asked);
        }

        // Who receives it is given back in the page: an address would keep it in the history.
        if (Repetition.HeldFor(context, acting.Asking) is { } wait)
        {
            return Showing(context, view, asked, wait: wait);
        }

        return (await acting.AskAsync(act, view, asked, context.RequestAborted))?.Outcome switch
        {
            CampaignOutcome.Done => PageRedirect.Of(context, $"{ScreenPaths.Releases}?{ReleaseListScreen.SentKey}"),
            CampaignOutcome.NotCuration => ScreenResult.NotFound(context),
            _ => Showing(context, view, asked, StatusCodes.Status503ServiceUnavailable)
        };
    });

    private static RazorComponentResult<ScreenFrame> Showing(HttpContext context, ReleaseView? view, ReleaseAsked? asked = null, int status = StatusCodes.Status200OK, int? wait = null)
    {
        var page = ScreenResult.Of(context, typeof(ReleaseRequestScreen), ReleaseRequestScreen.Title, new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(ReleaseRequestScreen.View)] = view,
            [nameof(ReleaseRequestScreen.Asked)] = asked,
            [nameof(ReleaseRequestScreen.NotRecorded)] = status != StatusCodes.Status200OK,
            [nameof(ReleaseRequestScreen.Wait)] = wait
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
