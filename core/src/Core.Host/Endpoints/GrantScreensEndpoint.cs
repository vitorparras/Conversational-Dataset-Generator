using Core.Host.Domains;
using Core.Host.Screens;
using Core.Persistence.People;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The screens of the grants (#601), for the curation of the domain of work alone: the list of the grants of the domain, with the situation filtered in the address, the form that grants,
/// and the pages that renew and confirm a revocation, each of a grant in force of the list. A refusal is the same form again with the error bound to its field and what was typed;
/// what was written takes the browser to the page that says it, marked in the address.
/// </summary>
internal static class GrantScreensEndpoint
{
    private const int GrantsPlace = 26;

    /// <summary>What the routes of the grants declare besides the list: the curation alone, with the domain of work granted (policy 006).</summary>
    internal static ScreenAccess Access { get; } = ScreenAccess.Unlisted(PersonFunctions.Curation);

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        _ = endpoints.MapGet(ScreenPaths.Grants, ListAsync).WithMetadata(ScreenAccess.Of(GrantsScreen.Title, GrantsPlace, PersonFunctions.Curation));
        _ = endpoints.MapGet(ScreenPaths.GrantNew, Form).WithMetadata(Access);
        _ = endpoints.MapPost(ScreenPaths.GrantNew, GrantActions.GrantAsync).WithMetadata(Access);
        _ = endpoints.MapGet(ScreenPaths.GrantRenew, RenewFormAsync).WithMetadata(Access);
        _ = endpoints.MapPost(ScreenPaths.GrantRenew, GrantActions.RenewAsync).WithMetadata(Access);
        _ = endpoints.MapGet(ScreenPaths.GrantRevoke, RevokeFormAsync).WithMetadata(Access);
        _ = endpoints.MapPost(ScreenPaths.GrantRevoke, GrantActions.RevokeAsync).WithMetadata(Access);
    }

    /// <summary>The form that grants, with what was typed and the refusal when the server refused it.</summary>
    internal static RazorComponentResult<ScreenFrame> FormOf(HttpContext context, GrantScope scope, GrantRequest? typed, GrantRefusal? refusal)
    {
        var screen = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(GrantFormScreen.Domain)] = scope.Domain,
            [nameof(GrantFormScreen.MaximumDays)] = scope.Desk.MaximumDays,
            [nameof(GrantFormScreen.Typed)] = typed,
            [nameof(GrantFormScreen.Refusal)] = refusal,
        };
        var page = ScreenResult.Of(context, typeof(GrantFormScreen), GrantFormScreen.Title, screen);
        page.StatusCode = refusal?.Status;
        return page;
    }

    /// <summary>The page of the renewal of the grant given, with the day typed and the refusal when the server refused it.</summary>
    internal static RazorComponentResult<ScreenFrame> RenewOf(HttpContext context, GrantLine line, string? typed, GrantRefusal? refusal)
    {
        var screen = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(GrantRenewScreen.Line)] = line,
            [nameof(GrantRenewScreen.Until)] = typed,
            [nameof(GrantRenewScreen.Refusal)] = refusal,
        };
        var page = ScreenResult.Of(context, typeof(GrantRenewScreen), GrantRenewScreen.Title, screen);
        page.StatusCode = refusal?.Status;
        return page;
    }

    /// <summary>The page that confirms the revocation of the grant given; <paramref name="notWritten"/> says the revocation before did not go through.</summary>
    internal static RazorComponentResult<ScreenFrame> RevokeOf(HttpContext context, GrantScope scope, GrantLine line, bool notWritten)
    {
        var screen = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(GrantRevokeScreen.Domain)] = scope.Domain,
            [nameof(GrantRevokeScreen.Line)] = line,
            [nameof(GrantRevokeScreen.NotWritten)] = notWritten,
        };
        var page = ScreenResult.Of(context, typeof(GrantRevokeScreen), GrantRevokeScreen.Title, screen);
        page.StatusCode = notWritten ? StatusCodes.Status409Conflict : null;
        return page;
    }

    /// <summary>With no database declared there is no grant to list, and the page says it is the host that cannot, as the other screens do.</summary>
    private static async Task<IResult> ListAsync(HttpContext context, [FromServices] GrantDesk? desk)
    {
        if (desk is null)
        {
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        if (GrantScope.Of(context, desk) is not { } scope)
        {
            return ScreenResult.NotFound(context);
        }

        var lines = await desk.ListAsync(scope.Domain, scope.Curator, context.RequestAborted);
        var query = context.Request.Query;
        var situation = query[GrantsScreen.SituationKey].ToString();
        var screen = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(GrantsScreen.Domain)] = scope.Domain,
            // shortcut: filtered in memory over the whole history of the domain; page it in the query when a domain holds hundreds of grants.
            [nameof(GrantsScreen.Lines)] = lines.Where(line => GrantsScreen.Shows(situation, line)).ToList(),
            [nameof(GrantsScreen.InForce)] = lines.Count(line => line.InForce),
            [nameof(GrantsScreen.EndingSoon)] = lines.Count(line => line.Situation == GrantSituation.EndsSoon),
            [nameof(GrantsScreen.NoticeLeadDays)] = desk.NoticeLeadDays,
            [nameof(GrantsScreen.Situation)] = situation,
            [nameof(GrantsScreen.Done)] = GrantsScreen.DoneOf(query, lines, scope.Domain),
        };
        return ScreenResult.Of(context, typeof(GrantsScreen), GrantsScreen.Title, screen);
    }

    private static IResult Form(HttpContext context, [FromServices] GrantDesk? desk) => desk switch
    {
        null => Results.StatusCode(StatusCodes.Status503ServiceUnavailable),
        _ when GrantScope.Of(context, desk) is { } scope => FormOf(context, scope, typed: null, refusal: null),
        _ => ScreenResult.NotFound(context),
    };

    private static async Task<IResult> RenewFormAsync(HttpContext context, long id, [FromServices] GrantDesk? desk) =>
        await GrantScope.TargetAsync(context, desk, id) switch
        {
            null when desk is null => Results.StatusCode(StatusCodes.Status503ServiceUnavailable),
            { } target => RenewOf(context, target.Line, typed: null, refusal: null),
            _ => ScreenResult.NotFound(context),
        };

    private static async Task<IResult> RevokeFormAsync(HttpContext context, long id, [FromServices] GrantDesk? desk) =>
        await GrantScope.TargetAsync(context, desk, id) switch
        {
            null when desk is null => Results.StatusCode(StatusCodes.Status503ServiceUnavailable),
            { } target => RevokeOf(context, target.Scope, target.Line, notWritten: false),
            _ => ScreenResult.NotFound(context),
        };
}
