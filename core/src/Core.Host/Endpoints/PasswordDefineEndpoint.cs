using Core.Host.Screens;
using Core.Persistence.People;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The definition of the password by the link of a reset, open, because whoever comes has no session: a link that counts shows the form, and the post defines the password and spends the
/// link. A code used, expired, replaced by a newer one or made up gets the one answer of an address that leads nowhere, so the page never tells which. The code and the password go in the
/// body of the post alone; a definition takes the browser with 303 to the same page with no code, which says it was defined.
/// </summary>
internal static class PasswordDefineEndpoint
{
    private const string DefinedKey = "definida";

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        _ = endpoints.MapGet(ScreenPaths.LinkDefine, ShowAsync).WithMetadata(new SessionOpen("the page that defines the password by a link, for a person with no password"));
        _ = endpoints.MapPost(ScreenPaths.LinkDefine, DefineAsync).WithMetadata(new SessionOpen("the form that defines the password by a link"));
    }

    /// <summary>The address of the link up to the code, on the host the request reached, which the administrator uses and the person opens.</summary>
    internal static string LinkPageOf(HttpRequest request) => $"{request.Scheme}://{request.Host}{request.PathBase}{ScreenPaths.LinkDefine}?{PasswordDefineScreen.CodeKey}=";

    private static async Task<IResult> ShowAsync(HttpContext context, [FromServices] PasswordResetLinks? links)
    {
        if (links is null)
        {
            return ScreenResult.Unavailable(context);
        }

        if (context.Request.Query.ContainsKey(DefinedKey))
        {
            return Page(context, code: null, PasswordDefineScreen.Problem.None, defined: true);
        }

        var code = context.Request.Query[PasswordDefineScreen.CodeKey].ToString();
        return await links.CountsAsync(code, context.RequestAborted) ? Page(context, code, PasswordDefineScreen.Problem.None, defined: false) : ScreenResult.NotFound(context);
    }

    private static async Task<IResult> DefineAsync(HttpContext context, [FromServices] PasswordResetLinks? links)
    {
        if (links is null)
        {
            return ScreenResult.Unavailable(context);
        }

        var form = await RequestReader.FormAsync(context);
        var code = form?[PasswordDefineScreen.CodeKey].ToString() ?? string.Empty;
        if (!await links.CountsAsync(code, context.RequestAborted))
        {
            return ScreenResult.NotFound(context);
        }

        var password = form?[PasswordDefineScreen.ReplacementField].ToString() ?? string.Empty;
        if (ProblemOf(password, form?[PasswordDefineScreen.RepeatField].ToString() ?? string.Empty) is { } problem)
        {
            return Refused(context, code, problem);
        }

        var defined = await links.DefineAsync(code, password, context.RequestAborted);
        return defined.Outcome switch
        {
            PersonOutcome.Done => PageRedirect.Of(context, $"{ScreenPaths.LinkDefine}?{DefinedKey}"),
            PersonOutcome.PasswordInvalid => Refused(context, code, PasswordDefineScreen.Problem.WeakReplacement),
            PersonOutcome.NotFound => ScreenResult.NotFound(context),
            _ => ScreenResult.Failure(context),
        };
    }

    private static PasswordDefineScreen.Problem? ProblemOf(string password, string repeated)
    {
        if (password.Length == 0)
        {
            return PasswordDefineScreen.Problem.EmptyReplacement;
        }

        return string.Equals(password, repeated, StringComparison.Ordinal) ? null : PasswordDefineScreen.Problem.Mismatch;
    }

    private static RazorComponentResult<ScreenFrame> Refused(HttpContext context, string code, PasswordDefineScreen.Problem problem)
    {
        var page = Page(context, code, problem, defined: false);
        page.StatusCode = StatusCodes.Status400BadRequest;
        return page;
    }

    private static RazorComponentResult<ScreenFrame> Page(HttpContext context, string? code, PasswordDefineScreen.Problem problem, bool defined) =>
        ScreenResult.Of(context, typeof(PasswordDefineScreen), PasswordDefineScreen.Title, new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(PasswordDefineScreen.Code)] = code,
            [nameof(PasswordDefineScreen.Shown)] = problem,
            [nameof(PasswordDefineScreen.Defined)] = defined,
        });
}
