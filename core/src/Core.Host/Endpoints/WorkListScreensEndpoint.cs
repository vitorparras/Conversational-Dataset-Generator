using System.Globalization;
using Core.Host.Marking;
using Core.Host.Screens;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The list of what the one who entered has to annotate in the domain of work, for the annotation alone, with the filter and the page in the address and both cut by the server.
/// Only the items assigned to them are read, and nothing of the material nor of anybody else. With no domain granted the list is empty and says why.
/// </summary>
internal static class WorkListScreensEndpoint
{
    private const int Place = 27;

    internal static void Map(IEndpointRouteBuilder endpoints) =>
        _ = endpoints.MapGet(ScreenPaths.WorkList, ShowAsync).WithMetadata(ScreenAccess.OfFunction(WorkListScreen.Title, Place, PersonFunctions.Annotation));

    private static async Task<IResult> ShowAsync(
        HttpContext context, [FromServices] WorkList? work, [FromServices] Campaigns? campaigns, [FromServices] DomainListing? listing, [FromServices] OpenedForms? opened)
    {
        if (work is null || campaigns is null || listing is null)
        {
            return ScreenResult.Unavailable(context);
        }

        var query = context.Request.Query;
        var situation = query[WorkListScreen.SituationKey].ToString();
        var asked = int.TryParse(query[WorkListScreen.PageKey], NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 1;
        var domain = await ActiveDomain.OfAsync(context, (name, token) => GrantedDomains.IdOfAsync(listing, name, token));
        var request = new WorkRequest(WorkListScreen.DraftedOf(situation), asked, WorkListScreen.Size);
        var page = domain is null ? null : await work.PageAsync(domain.Id, RequestReader.ReaderOf(context), request, context.RequestAborted);
        var screen = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(WorkListScreen.Work)] = page,
            [nameof(WorkListScreen.WithoutCampaign)] =
                domain is not null && await campaigns.CurrentAsync(new CampaignAct(domain.Id, RequestReader.ReaderOf(context)), context.RequestAborted) is null,
            [nameof(WorkListScreen.Situation)] = situation,
            [nameof(WorkListScreen.Recorded)] = RecordedOf(query, opened, RequestReader.ReaderOf(context)),
        };
        return ScreenResult.Of(context, typeof(WorkListScreen), WorkListScreen.Title, screen);
    }

    // The address alone proves nothing: only the opening of the person that recorded an annotation gives the notice.
    private static WorkListScreen.Outcome? RecordedOf(IQueryCollection address, OpenedForms? opened, long reader)
    {
        if (opened?.HasRecorded(address[WorkListScreen.RecordedKey], reader) != true)
        {
            return null;
        }

        return address.ContainsKey(WorkListScreen.BeforeKey) ? WorkListScreen.Outcome.Before : WorkListScreen.Outcome.Now;
    }
}
