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
        // The review is the answer of the form; asked for by its address, it has nothing to show.
        _ = endpoints.MapGet(ScreenPaths.CampaignReview, (HttpContext context) => PageRedirect.Of(context, ScreenPaths.CampaignNew)).WithMetadata(ScreenAccess.WithoutEntry(PersonFunctions.Curation));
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
            ? Asking(context, new Refused(CampaignTyped.Of(FormCollection.Empty), ground))
            : PageRedirect.Of(context, ScreenPaths.Campaign));

    private static Task<IResult> ReviewAsync(HttpContext context, [AsParameters] CampaignSources sources) => ActingAsync(context, sources, async acting =>
        await ReviewedAsync(context, acting, CampaignTyped.Of(await RequestReader.FormAsync(context) ?? FormCollection.Empty)));

    private static async Task<IResult> ReviewedAsync(HttpContext context, Acting acting, CampaignTyped typed)
    {
        var declared = typed.Declared();
        var ground = await acting.GroundAsync(declared, context.RequestAborted);
        var defects = CampaignRule.DefectsOf(declared, ground);
        return defects.Count > 0
            ? Asking(context, new Refused(typed, ground) { Defects = defects, Reviewing = true })
            : ScreenResult.Of(context, typeof(CampaignReviewScreen), CampaignReviewScreen.Title, new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                [nameof(CampaignReviewScreen.Typed)] = typed,
                [nameof(CampaignReviewScreen.Declared)] = declared,
                [nameof(CampaignReviewScreen.Version)] = ground.Setting.TaxonomyVersion,
                [nameof(CampaignReviewScreen.Items)] = ground.Items,
                [nameof(CampaignReviewScreen.ItemsDigest)] = ground.ItemsDigest,
                [nameof(CampaignReviewScreen.Who)] = ground.Annotators.Where(person => declared.People.Contains(person.Id)).Select(person => person.Name).ToList(),
            });
    }

    private static Task<IResult> OpenAsync(HttpContext context, [AsParameters] CampaignSources sources) => ActingAsync(context, sources, async acting =>
    {
        var form = await RequestReader.FormAsync(context) ?? FormCollection.Empty;
        var typed = CampaignTyped.Of(form);
        var declared = typed.Declared();
        var changing = form.ContainsKey(CampaignReviewScreen.ChangeField);

        // Nothing opens before the page that shows what freezes was seen.
        if (!changing && declared.Reviewed is null)
        {
            return await ReviewedAsync(context, acting, typed);
        }

        var result = changing ? null : await acting.Campaigns.OpenAsync(acting.Act, declared, acting.Setting, context.RequestAborted);
        if (result?.Outcome is CampaignOutcome.Done)
        {
            return PageRedirect.Of(context, ScreenPaths.Campaign);
        }

        if (result?.Outcome is CampaignOutcome.NotCuration)
        {
            return ScreenResult.NotFound(context);
        }

        var notRecorded = result?.Outcome is CampaignOutcome.NotRecorded;
        var page = Asking(context, new Refused(typed, await acting.GroundAsync(declared, context.RequestAborted)) { Defects = result?.Defects ?? [], NotRecorded = notRecorded });
        page.StatusCode = notRecorded ? StatusCodes.Status503ServiceUnavailable : StatusCodes.Status200OK;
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

    private static RazorComponentResult<ScreenFrame> Asking(HttpContext context, Refused refused) =>
        ScreenResult.Of(context, typeof(CampaignFormScreen), CampaignFormScreen.Title, new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(CampaignFormScreen.Typed)] = refused.Typed,
            [nameof(CampaignFormScreen.Readers)] = refused.Ground.Annotators,
            [nameof(CampaignFormScreen.Defects)] = refused.Defects,
            [nameof(CampaignFormScreen.Reviewing)] = refused.Reviewing,
            [nameof(CampaignFormScreen.LargestShare)] = refused.Ground.LargestShare,
            [nameof(CampaignFormScreen.NotRecorded)] = refused.NotRecorded,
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

    /// <summary>The declaration the form is shown with, over what the domain has, and what kept it from going on, if anything did.</summary>
    private sealed record Refused(CampaignTyped Typed, CampaignGround Ground)
    {
        internal IReadOnlyList<CampaignDefect> Defects { get; init; } = [];

        /// <summary>Whether it was only reviewed, and not opened.</summary>
        internal bool Reviewing { get; init; }

        internal bool NotRecorded { get; init; }
    }

    private sealed record Acting(Campaigns Campaigns, CampaignAct Act, CampaignSetting Setting, DateTimeOffset Now)
    {
        internal Task<CampaignGround> GroundAsync(CampaignDeclaration? declared, CancellationToken cancellationToken) => Campaigns.GroundAsync(Act, declared, Setting, cancellationToken);
    }
}
