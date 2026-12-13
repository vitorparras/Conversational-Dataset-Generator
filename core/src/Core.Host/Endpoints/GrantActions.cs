using System.Globalization;
using Core.Host.Domains;
using Core.Host.Screens;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The posts of the screens of the grants (#601): grant, renew and revoke, each by the curator of the session in the domain of work. A refusal is the page again with the error at its field;
/// what was written takes the browser to the list, which says it.
/// </summary>
internal static class GrantActions
{
    internal static async Task<IResult> GrantAsync(HttpContext context, [FromServices] GrantDesk? desk)
    {
        if (desk is null)
        {
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        if (GrantScope.Of(context, desk) is not { } scope)
        {
            return ScreenResult.NotFound(context);
        }

        var form = await RequestReader.FormAsync(context);
        var request = new GrantRequest(
            ValueOf(form, GrantRefusal.GranteeField), ValueOf(form, GrantRefusal.FunctionField), ValueOf(form, GrantRefusal.UntilField),
            ValueOf(form, GrantRefusal.PurposeField), ValueOf(form, GrantRefusal.TermField));
        if (await desk.GrantAsync(scope.Curator, scope.Domain, request, context.RequestAborted) is { } refusal)
        {
            return GrantScreensEndpoint.FormOf(context, scope, request, refusal);
        }

        var made = await InForceOfAsync(scope, request.Grantee.Trim(), context.RequestAborted);
        return PageRedirect.Of(context, Marked(GrantsScreen.GrantedKey, made));
    }

    internal static async Task<IResult> RenewAsync(HttpContext context, long id, [FromServices] GrantDesk? desk)
    {
        if (desk is null)
        {
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        if (await GrantScope.TargetAsync(context, desk, id) is not { } target)
        {
            return ScreenResult.NotFound(context);
        }

        var until = ValueOf(await RequestReader.FormAsync(context), GrantRefusal.UntilField);
        var scope = target.Scope;
        if (await desk.RenewAsync(scope.Curator, scope.Domain, target.Line, until, context.RequestAborted) is { } refusal)
        {
            return GrantScreensEndpoint.RenewOf(context, target.Line, until, refusal);
        }

        var made = await InForceOfAsync(scope, target.Line.Grantee, context.RequestAborted);
        return PageRedirect.Of(context, Marked(GrantsScreen.RenewedKey, made));
    }

    internal static async Task<IResult> RevokeAsync(HttpContext context, long id, [FromServices] GrantDesk? desk)
    {
        if (desk is null)
        {
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        if (await GrantScope.TargetAsync(context, desk, id) is not { } target)
        {
            return ScreenResult.NotFound(context);
        }

        var scope = target.Scope;
        if (await desk.RevokeAsync(scope.Curator, scope.Domain, target.Line, context.RequestAborted) is not { } ended)
        {
            return GrantScreensEndpoint.RevokeOf(context, scope, target.Line, notWritten: true);
        }

        var sessions = ended.ToString(CultureInfo.InvariantCulture);
        return PageRedirect.Of(context, $"{Marked(GrantsScreen.RevokedKey, target.Line.Id)}&{GrantsScreen.SessionsKey}={sessions}");
    }

    /// <summary>The identifier of the grant in force of the person, the one just written; 0 when another revoked it in between, and the list then says nothing.</summary>
    private static async Task<long> InForceOfAsync(GrantScope scope, string grantee, CancellationToken cancellationToken) =>
        (await scope.Desk.ListAsync(scope.Domain, scope.Curator, cancellationToken)).FirstOrDefault(line => line.InForce && string.Equals(line.Grantee, grantee, StringComparison.Ordinal))?.Id ?? 0;

    private static string Marked(string key, long id) => string.Create(CultureInfo.InvariantCulture, $"{ScreenPaths.Grants}?{key}={id}");

    private static string ValueOf(IFormCollection? form, string field) => form is null ? string.Empty : form[field].ToString();
}
