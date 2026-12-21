using System.Globalization;
using Core.Host.Screens;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// Who has what of the campaign of the domain of work, by code and for the curation alone: the counts of each code, the confirmation and the new draw of what was left by who no longer
/// annotates, and the name behind one code, which only a POST gives, after the chain records who asked. No route gives an item to a chosen person, which would undo the draw.
/// </summary>
internal static class AssignmentScreensEndpoint
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        _ = endpoints.MapGet(ScreenPaths.CampaignAssignment, ShowAsync).WithMetadata(ScreenAccess.WithoutEntry(PersonFunctions.Curation));
        _ = endpoints.MapGet(ScreenPaths.CampaignRedistribution, ConfirmAsync).WithMetadata(ScreenAccess.WithoutEntry(PersonFunctions.Curation));
        _ = endpoints.MapPost(ScreenPaths.CampaignRedistribution, RedistributeAsync).WithMetadata(ScreenAccess.WithoutEntry(PersonFunctions.Curation));
        _ = endpoints.MapGet(ScreenPaths.CampaignCode, AskAsync).WithMetadata(ScreenAccess.WithoutEntry(PersonFunctions.Curation));
        _ = endpoints.MapPost(ScreenPaths.CampaignCode, LookUpAsync).WithMetadata(ScreenAccess.WithoutEntry(PersonFunctions.Curation));
    }

    private static Task<IResult> ShowAsync(HttpContext context, [AsParameters] AssignmentSources sources) => ActingAsync(context, sources, acting =>
        Task.FromResult<IResult>(Showing(context, acting.Board, alreadyDrawn: false)));

    private static Task<IResult> ConfirmAsync(HttpContext context, [AsParameters] AssignmentSources sources) => ActingAsync(context, sources, acting =>
        Task.FromResult(Confirming(context, acting.Board, RedistributionScreen.Shown.Confirm)));

    private static Task<IResult> RedistributeAsync(HttpContext context, [AsParameters] AssignmentSources sources) => ActingAsync(context, sources, async acting =>
    {
        var form = await RequestReader.FormAsync(context) ?? FormCollection.Empty;
        var result = await acting.Assignments.RedistributeAsync(acting.Act, CampaignOf(form), form[RedistributionScreen.DivisionField].ToString(), context.RequestAborted);
        return result.Outcome switch
        {
            CampaignOutcome.NotCuration => ScreenResult.NotFound(context),
            CampaignOutcome.Changed => Undrawn(context, await acting.Assignments.BoardAsync(acting.Act.DomainId, context.RequestAborted) ?? acting.Board, DrawsOf(form)),
            CampaignOutcome.NotRecorded => Confirming(context, acting.Board, RedistributionScreen.Shown.NotRecorded),
            _ => PageRedirect.Of(context, ScreenPaths.CampaignAssignment),
        };
    });

    private static Task<IResult> AskAsync(HttpContext context, string codigo, [AsParameters] AssignmentSources sources) => ActingAsync(context, sources, async acting =>
        acting.Board.Shares.Any(share => share.Label == codigo) ? await NamingAsync(context, acting, acting.Board.Campaign, codigo) : ScreenResult.NotFound(context));

    private static Task<IResult> LookUpAsync(HttpContext context, string codigo, [AsParameters] AssignmentSources sources) => ActingAsync(context, sources, async acting =>
    {
        // The campaign is the one the page showed: with another opened meanwhile, the code is still of who the person asked about.
        var form = await RequestReader.FormAsync(context) ?? FormCollection.Empty;
        var asked = new LabelAsked(CampaignOf(form), codigo, SeenOf(form));
        var found = await acting.Assignments.LookUpAsync(acting.Act, asked, context.RequestAborted);
        return found.Outcome is CampaignOutcome.Done or CampaignOutcome.NotRecorded or CampaignOutcome.Changed
            ? await NamingAsync(context, acting, asked.Campaign, codigo, found)
            : ScreenResult.NotFound(context);
    });

    // A form that does not say it is answered as one sent again, with the button and no name.
    private static long SeenOf(IFormCollection form) =>
        long.TryParse(form[CodeScreen.SeenField].ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out var seen) ? seen : -1;

    // None, which no campaign is, when the form does not say it.
    private static long CampaignOf(IFormCollection form) =>
        long.TryParse(form[RedistributionScreen.CampaignField].ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out var campaign) ? campaign : 0;

    // More draws than the page had seen: another confirmation came first, and this one is told so instead of being asked again.
    private static IResult Undrawn(HttpContext context, AssignmentBoard board, int? seen) =>
        board.Draws.Count > seen ? Showing(context, board, alreadyDrawn: true) : Confirming(context, board, RedistributionScreen.Shown.Changed);

    // None when the form does not say it.
    private static int? DrawsOf(IFormCollection form) =>
        int.TryParse(form[RedistributionScreen.DrawsField].ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out var draws) ? draws : null;

    private static RazorComponentResult<ScreenFrame> Showing(HttpContext context, AssignmentBoard board, bool alreadyDrawn) =>
        ScreenResult.Of(context, typeof(AssignmentScreen), AssignmentScreen.TitleOf(board), new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(AssignmentScreen.Board)] = board,
            [nameof(AssignmentScreen.AlreadyDrawn)] = alreadyDrawn,
        });

    // With nothing left there is nothing to confirm: the page of the assignment says how it is now.
    private static IResult Confirming(HttpContext context, AssignmentBoard board, RedistributionScreen.Shown shown)
    {
        if (!board.Open || board.Left == 0)
        {
            return PageRedirect.Of(context, ScreenPaths.CampaignAssignment);
        }

        var page = ScreenResult.Of(context, typeof(RedistributionScreen), RedistributionScreen.Title, new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(RedistributionScreen.Board)] = board,
            [nameof(RedistributionScreen.Showing)] = shown,
        });
        page.StatusCode = shown is RedistributionScreen.Shown.NotRecorded ? StatusCodes.Status503ServiceUnavailable : StatusCodes.Status200OK;
        return page;
    }

    private static async Task<IResult> NamingAsync(HttpContext context, Acting acting, long campaign, string code, LabelLookup? found = null)
    {
        var page = ScreenResult.Of(context, typeof(CodeScreen), CodeScreen.TitleOf(code, found), new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(CodeScreen.Campaign)] = campaign,
            [nameof(CodeScreen.Code)] = code,
            [nameof(CodeScreen.Found)] = found,
            [nameof(CodeScreen.Lookups)] = await acting.Assignments.LookupsAsync(acting.Act, campaign, code, context.RequestAborted),
        });
        page.StatusCode = found?.Outcome switch
        {
            CampaignOutcome.NotRecorded => StatusCodes.Status503ServiceUnavailable,
            CampaignOutcome.Changed => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status200OK,
        };
        return page;
    }

    /// <summary>The step, with who acts, where and what the campaign has now; without a database, a session, a domain of work or a campaign, the answer that says so.</summary>
    private static async Task<IResult> ActingAsync(HttpContext context, AssignmentSources sources, Func<Acting, Task<IResult>> step)
    {
        if (sources is not { Assignments: { } assignments, Listing: { } listing })
        {
            return ScreenResult.Unavailable(context);
        }

        if (RequestReader.SessionOf(context) is not { } person || await ActiveDomain.OfAsync(context, (name, token) => GrantedDomains.IdOfAsync(listing, name, token)) is not { } domain)
        {
            return ScreenResult.NotFound(context);
        }

        return await assignments.BoardAsync(domain.Id, context.RequestAborted) is { } board
            ? await step(new Acting(assignments, new CampaignAct(domain.Id, person), board))
            : PageRedirect.Of(context, ScreenPaths.Campaign);
    }

    /// <summary>What the screens of the assignment are answered with; without a database there is neither.</summary>
    internal sealed record AssignmentSources([FromServices] CampaignAssignments? Assignments, [FromServices] DomainListing? Listing);

    private sealed record Acting(CampaignAssignments Assignments, CampaignAct Act, AssignmentBoard Board);
}
