using System.Globalization;
using Core.Annotation;
using Core.Host.Releasing;
using Core.Host.Screens;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.People;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>The screens of the requests to export: the list, and the form that asks for the campaign that closed last, or says everything that stops it.</summary>
internal static class ExportScreensEndpoint
{
    private const int Place = 35;

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        _ = endpoints.MapGet(ScreenPaths.Exports, ListAsync).WithMetadata(ScreenAccess.Of(ExportListScreen.Title, Place, PersonFunctions.Curation));
        _ = endpoints.MapGet(ScreenPaths.ExportNew, ShowAsync).WithMetadata(ScreenAccess.WithoutEntry(PersonFunctions.Curation));
        _ = endpoints.MapPost(ScreenPaths.ExportNew, AskAsync).WithMetadata(ScreenAccess.WithoutEntry(PersonFunctions.Curation));
    }

    private static Task<IResult> ListAsync(HttpContext context, [FromServices] ReleaseDesk? desk) => ActingAsync(context, desk, async (acting, act) =>
    {
        var query = context.Request.Query;
        var page = int.TryParse(query[ExportListScreen.PageKey], NumberStyles.None, CultureInfo.InvariantCulture, out var asked) && asked > 0 ? asked : 1;
        return ScreenResult.Of(context, typeof(ExportListScreen), ExportListScreen.Title, new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(ExportListScreen.Found)] = await acting.RequestsAsync(act, page, context.RequestAborted),
            [nameof(ExportListScreen.Page)] = page,
            [nameof(ExportListScreen.Sent)] = query.ContainsKey(ExportListScreen.SentKey)
        });
    });

    private static Task<IResult> ShowAsync(HttpContext context, [FromServices] ReleaseDesk? desk, [FromServices] TaxonomiesInForce kept) =>
        ActingAsync(context, desk, async (acting, act) => Showing(context, (await acting.ReadAsync(act.DomainId, asked: null, context.RequestAborted))?.In(kept.Of(act.DomainId)?.Taxonomy)));

    /// <summary>Measures again by what was chosen, whatever the page showed, and keeps the request only when nothing stops it.</summary>
    private static Task<IResult> AskAsync(HttpContext context, [FromServices] ReleaseDesk? desk, [FromServices] TaxonomiesInForce kept) => ActingAsync(context, desk, async (acting, act) =>
    {
        var asked = ExportAsked.Of(await RequestReader.FormAsync(context) ?? FormCollection.Empty);
        var view = (await acting.ReadAsync(act.DomainId, asked, context.RequestAborted))?.In(kept.Of(act.DomainId)?.Taxonomy);
        if (view is null || !view.Takes(asked))
        {
            return Showing(context, view, asked);
        }

        return (await acting.AskAsync(act, view, asked, context.RequestAborted))?.Outcome switch
        {
            CampaignOutcome.Done => PageRedirect.Of(context, $"{ScreenPaths.Exports}?{ExportListScreen.SentKey}"),
            CampaignOutcome.NotCuration => ScreenResult.NotFound(context),
            _ => Showing(context, view, asked, StatusCodes.Status503ServiceUnavailable)
        };
    });

    private static RazorComponentResult<ScreenFrame> Showing(HttpContext context, ReleaseView? view, ExportAsked? asked = null, int status = StatusCodes.Status200OK)
    {
        var page = ScreenResult.Of(context, typeof(ExportRequestScreen), ExportRequestScreen.Title, new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(ExportRequestScreen.View)] = view,
            [nameof(ExportRequestScreen.Asked)] = asked,
            [nameof(ExportRequestScreen.NotRecorded)] = status != StatusCodes.Status200OK
        });
        page.StatusCode = status;
        return page;
    }

    /// <summary>The act of who entered in the domain of work; no domain granted answers as a route that is not there.</summary>
    private static async Task<IResult> ActingAsync(HttpContext context, ReleaseDesk? desk, Func<ReleaseDesk, CampaignAct, Task<IResult>> step)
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
