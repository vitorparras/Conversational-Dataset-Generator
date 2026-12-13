using System.Globalization;
using Core.Host.Operators;
using Core.Host.Screens;
using Core.Persistence.People;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The reset of the password of another person, for the technical administration alone: the page asks for the confirmation, and the post resets, ends the sessions and answers with
/// what was done. The link goes by e-mail and never to the page, or, with no e-mail, comes in the answer of the post alone, once and with no cache, never in the address of a page.
/// </summary>
internal static class OperatorResetEndpoint
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        _ = endpoints.MapGet(ScreenPaths.OperatorReset, ShowAsync).WithMetadata(OperatorScreensEndpoint.Access);
        _ = endpoints.MapPost(ScreenPaths.OperatorReset, ResetAsync).WithMetadata(OperatorScreensEndpoint.Access);
    }

    /// <summary>The address of the page of the reset of a person.</summary>
    internal static string Of(long id) => ScreenPaths.OperatorReset.Replace("{id}", id.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);

    private static async Task<IResult> ShowAsync(
        long id, HttpContext context, [FromServices] OperatorAdministration? staff, [FromServices] CredentialReset? reset, [FromServices] PersonEmails? emails)
    {
        if (staff is null || reset is null || emails is null)
        {
            return ScreenResult.Unavailable(context);
        }

        if (await staff.Registry.NameOfAsync(id, context.RequestAborted) is not { } name)
        {
            return ScreenResult.NotFound(context);
        }

        var active = await staff.Registry.ActiveFunctionOfAsync(id, context.RequestAborted) is not null;
        var mails = active && reset.Mails && await emails.AddressOfAsync(id, context.RequestAborted) is not null;
        return Page(context, new OperatorResetScreen.Shown(id, name, active, mails), done: null);
    }

    private static async Task<IResult> ResetAsync(long id, HttpContext context, [FromServices] OperatorAdministration? staff, [FromServices] CredentialReset? reset)
    {
        if (staff is null || reset is null || RequestReader.SessionOf(context) is not { } author)
        {
            return ScreenResult.Unavailable(context);
        }

        if (await staff.Registry.NameOfAsync(id, context.RequestAborted) is not { } name)
        {
            return ScreenResult.NotFound(context);
        }

        var done = await reset.ResetAsync(author, id, PasswordDefineEndpoint.LinkPageOf(context.Request), context.RequestAborted);
        return done.Result.Outcome switch
        {
            PersonOutcome.Done => Page(context, new OperatorResetScreen.Shown(id, name, Active: true, done.Channel == ResetChannel.Mailed), done),
            PersonOutcome.Deactivated => WithStatus(Page(context, new OperatorResetScreen.Shown(id, name, Active: false, Mails: false), done: null), StatusCodes.Status409Conflict),
            PersonOutcome.NotFound => ScreenResult.NotFound(context),
            _ => ScreenResult.Failure(context),
        };
    }

    private static RazorComponentResult WithStatus(RazorComponentResult page, int status)
    {
        page.StatusCode = status;
        return page;
    }

    private static RazorComponentResult<ScreenFrame> Page(HttpContext context, OperatorResetScreen.Shown target, LinkReset? done) =>
        ScreenResult.Of(context, typeof(OperatorResetScreen), OperatorResetScreen.Title, new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(OperatorResetScreen.Subject)] = target,
            [nameof(OperatorResetScreen.Reset)] = done is null ? null : new OperatorResetScreen.Answer(done.SessionsEnded, done.Link, done.Channel == ResetChannel.ByHandAfterMailFailed),
        });
}
