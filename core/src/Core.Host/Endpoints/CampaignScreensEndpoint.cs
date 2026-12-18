using System.Globalization;
using Core.Host.Campaigning;
using Core.Host.Marking;
using Core.Host.Screens;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The campaign of the domain of work, for the curation alone: what was declared and when, the form that declares one, the page that shows everything that freezes before it opens, and
/// the closing. No route changes a campaign that is open.
/// </summary>
internal static class CampaignScreensEndpoint
{
    private const int Place = 18;

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        _ = endpoints.MapGet(ScreenPaths.Campaign, ShowAsync).WithMetadata(ScreenAccess.Of(CampaignScreen.Title, Place, PersonFunctions.Curation));
        _ = endpoints.MapPost(ScreenPaths.Campaign, OpenAsync).WithMetadata(ScreenAccess.WithoutEntry(PersonFunctions.Curation));
        _ = endpoints.MapGet(ScreenPaths.CampaignNew, FormAsync).WithMetadata(ScreenAccess.WithoutEntry(PersonFunctions.Curation));
        _ = endpoints.MapPost(ScreenPaths.CampaignReview, ReviewAsync).WithMetadata(ScreenAccess.WithoutEntry(PersonFunctions.Curation));
        _ = endpoints.MapGet(ScreenPaths.CampaignClose, ConfirmAsync).WithMetadata(ScreenAccess.WithoutEntry(PersonFunctions.Curation));
        _ = endpoints.MapPost(ScreenPaths.CampaignClose, CloseAsync).WithMetadata(ScreenAccess.WithoutEntry(PersonFunctions.Curation));
    }

    private static Task<IResult> ShowAsync(HttpContext context, [AsParameters] CampaignSources sources) => ActingAsync(context, sources, async acting =>
        ScreenResult.Of(context, typeof(CampaignScreen), CampaignScreen.Title, new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(CampaignScreen.Latest)] = await acting.Campaigns.LatestAsync(acting.Act.DomainId, context.RequestAborted),
        }));

    private static Task<IResult> FormAsync(HttpContext context, [AsParameters] CampaignSources sources) => ActingAsync(context, sources, async acting =>
        await acting.GroundAsync(null, context.RequestAborted) is { AnotherOpen: false } ground
            ? Asking(context, CampaignTyped.Of(FormCollection.Empty), ground, [])
            : PageRedirect.Of(context, ScreenPaths.Campaign));

    private static Task<IResult> ReviewAsync(HttpContext context, [AsParameters] CampaignSources sources) => ActingAsync(context, sources, async acting =>
    {
        var typed = CampaignTyped.Of(await RequestReader.FormAsync(context) ?? FormCollection.Empty);
        var declared = typed.Declared();
        var ground = await acting.GroundAsync(declared, context.RequestAborted);
        var defects = CampaignRule.DefectsOf(declared, ground);
        return defects.Count > 0
            ? Asking(context, typed, ground, defects)
            : ScreenResult.Of(context, typeof(CampaignReviewScreen), CampaignReviewScreen.Title, new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                [nameof(CampaignReviewScreen.Typed)] = typed,
                [nameof(CampaignReviewScreen.Declared)] = declared,
                [nameof(CampaignReviewScreen.Version)] = ground.Setting.TaxonomyVersion,
                [nameof(CampaignReviewScreen.Items)] = ground.Items,
                [nameof(CampaignReviewScreen.Who)] = ground.Annotators.Where(person => declared.People.Contains(person.Id)).Select(person => person.Name).ToList(),
            });
    });

    private static Task<IResult> OpenAsync(HttpContext context, [AsParameters] CampaignSources sources) => ActingAsync(context, sources, async acting =>
    {
        var form = await RequestReader.FormAsync(context) ?? FormCollection.Empty;
        var typed = CampaignTyped.Of(form);
        var declared = typed.Declared();
        var changing = form.ContainsKey(CampaignReviewScreen.ChangeField);
        var result = changing ? null : await acting.Campaigns.OpenAsync(acting.Act, declared, acting.Setting, context.RequestAborted);
        if (result?.Outcome is CampaignOutcome.Done)
        {
            return PageRedirect.Of(context, ScreenPaths.Campaign);
        }

        if (result?.Outcome is CampaignOutcome.NotCuration)
        {
            return ScreenResult.NotFound(context);
        }

        var page = Asking(context, typed, await acting.GroundAsync(declared, context.RequestAborted), result?.Defects ?? [], result?.Outcome is CampaignOutcome.NotRecorded);
        page.StatusCode = result?.Outcome is CampaignOutcome.NotRecorded ? StatusCodes.Status503ServiceUnavailable : StatusCodes.Status200OK;
        return page;
    });

    private static Task<IResult> ConfirmAsync(HttpContext context, [AsParameters] CampaignSources sources) => ActingAsync(context, sources, async acting =>
        await acting.Campaigns.LatestAsync(acting.Act.DomainId, context.RequestAborted) is { ClosedAt: null } open
            ? Confirming(context, acting, open, notRecorded: false)
            : PageRedirect.Of(context, ScreenPaths.Campaign));

    private static Task<IResult> CloseAsync(HttpContext context, [AsParameters] CampaignSources sources) => ActingAsync(context, sources, async acting =>
    {
        var sent = (await RequestReader.FormAsync(context))?[CampaignCloseScreen.CampaignField].ToString();
        _ = long.TryParse(sent, NumberStyles.None, CultureInfo.InvariantCulture, out var campaign);
        var result = await acting.Campaigns.CloseAsync(acting.Act, campaign, context.RequestAborted);
        if (result.Outcome is CampaignOutcome.NotCuration)
        {
            return ScreenResult.NotFound(context);
        }

        // One that is no longer open is shown as it is, closed by another page or by another person.
        if (result.Outcome is not CampaignOutcome.NotRecorded || await acting.Campaigns.LatestAsync(acting.Act.DomainId, context.RequestAborted) is not { ClosedAt: null } open)
        {
            return PageRedirect.Of(context, ScreenPaths.Campaign);
        }

        var page = Confirming(context, acting, open, notRecorded: true);
        page.StatusCode = StatusCodes.Status503ServiceUnavailable;
        return page;
    });

    private static RazorComponentResult<ScreenFrame> Asking(
        HttpContext context, CampaignTyped typed, CampaignGround ground, IReadOnlyList<CampaignDefect> defects, bool notRecorded = false) =>
        ScreenResult.Of(context, typeof(CampaignFormScreen), CampaignFormScreen.Title, new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(CampaignFormScreen.Typed)] = typed,
            [nameof(CampaignFormScreen.Readers)] = ground.Annotators,
            [nameof(CampaignFormScreen.Defects)] = defects,
            [nameof(CampaignFormScreen.LargestShare)] = ground.LargestShare,
            [nameof(CampaignFormScreen.NotRecorded)] = notRecorded,
        });

    private static RazorComponentResult<ScreenFrame> Confirming(HttpContext context, Acting acting, Campaign open, bool notRecorded) =>
        ScreenResult.Of(context, typeof(CampaignCloseScreen), CampaignCloseScreen.Title, new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(CampaignCloseScreen.Open)] = open,
            [nameof(CampaignCloseScreen.Reached)] = open.ReachedStop(acting.Now),
            [nameof(CampaignCloseScreen.NotRecorded)] = notRecorded,
        });

    /// <summary>The step, with who acts and where; without a database, a session or a domain of work, the answer that says so.</summary>
    private static async Task<IResult> ActingAsync(HttpContext context, CampaignSources sources, Func<Acting, Task<IResult>> step)
    {
        if (sources is not { Campaigns: { } campaigns, Listing: { } listing, Marking: { } desk })
        {
            return ScreenResult.Unavailable(context);
        }

        if (RequestReader.SessionOf(context) is not { } person || await ActiveDomain.OfAsync(context, (name, token) => GrantedDomains.IdOfAsync(listing, name, token)) is not { } domain)
        {
            return ScreenResult.NotFound(context);
        }

        var setting = new CampaignSetting(desk.InForce.Of(domain.Id)?.Taxonomy.Version, desk.Mechanism.Version is not null);
        return await step(new Acting(campaigns, new CampaignAct(domain.Id, person), setting, sources.Time.GetUtcNow()));
    }

    /// <summary>What the screens of the campaign are answered with; without a database there is neither the campaigns nor the domains.</summary>
    internal sealed record CampaignSources(
        [FromServices] Campaigns? Campaigns, [FromServices] DomainListing? Listing, [FromServices] MarkingDesk? Marking, [FromServices] TimeProvider Time);

    private sealed record Acting(Campaigns Campaigns, CampaignAct Act, CampaignSetting Setting, DateTimeOffset Now)
    {
        internal Task<CampaignGround> GroundAsync(CampaignDeclaration? declared, CancellationToken cancellationToken) => Campaigns.GroundAsync(Act, declared, Setting, cancellationToken);
    }
}
