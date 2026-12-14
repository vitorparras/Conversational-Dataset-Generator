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

        if (id == RequestReader.SessionOf(context) || await staff.Registry.NameOfAsync(id, context.RequestAborted) is not { } name)
        {
            return ScreenResult.NotFound(context);
        }

        var active = await staff.Registry.ActiveFunctionOfAsync(id, context.RequestAborted) is not null;
        var mails = active && reset.Mails && await emails.AddressOfAsync(id, context.RequestAborted) is not null;
        var facts = new OperatorResetScreen.Asked(reset.OpenOf(id), reset.Lifetime, await reset.IssuedOfAsync(id, context.RequestAborted));
        return Page(context, new OperatorResetScreen.Shown(id, name, active, mails), new() { [nameof(OperatorResetScreen.Facts)] = facts });
    }

    private static async Task<IResult> ResetAsync(long id, HttpContext context, [FromServices] OperatorAdministration? staff, [FromServices] CredentialReset? reset)
    {
        if (staff is null || reset is null || RequestReader.SessionOf(context) is not { } author)
        {
            return ScreenResult.Unavailable(context);
        }

        // The own password is changed in the own account, with the current one: the list offers no reset of it, and a post typed by hand does not do it either.
        if (id == author || await staff.Registry.NameOfAsync(id, context.RequestAborted) is not { } name)
        {
            return ScreenResult.NotFound(context);
        }

        var form = await RequestReader.FormAsync(context);
        var seen = long.TryParse(form?[OperatorResetScreen.SeenKey], NumberStyles.None, CultureInfo.InvariantCulture, out var counted) ? counted : -1;
        if (await reset.ResetAsync(author, id, seen, context.RequestAborted) is not { } done)
        {
            // A page older than the last reset tells first that the person is no longer active, if they were deactivated since: that is what stops any new reset.
            return await staff.Registry.ActiveFunctionOfAsync(id, context.RequestAborted) is null
                ? Deactivated(context, id, name)
                : WithStatus(Page(context, new OperatorResetScreen.Shown(id, name, Active: true, Mails: false), new() { [nameof(OperatorResetScreen.Stale)] = true }), StatusCodes.Status409Conflict);
        }

        return done.Result.Outcome switch
        {
            PersonOutcome.Done => Page(context, new OperatorResetScreen.Shown(id, name, Active: true, done.Channel == ResetChannel.Mailed), new() { [nameof(OperatorResetScreen.Reset)] = AnswerOf(done) }),
            PersonOutcome.Deactivated => Deactivated(context, id, name),
            PersonOutcome.NotFound => ScreenResult.NotFound(context),
            _ => ScreenResult.Failure(context),
        };
    }

    private static RazorComponentResult Deactivated(HttpContext context, long id, string name) =>
        WithStatus(Page(context, new OperatorResetScreen.Shown(id, name, Active: false, Mails: false), new()), StatusCodes.Status409Conflict);

    private static OperatorResetScreen.Answer AnswerOf(LinkReset done) => new(done.SessionsEnded, done.Link, done.Channel == ResetChannel.ByHandAfterMailFailed);

    private static RazorComponentResult WithStatus(RazorComponentResult page, int status)
    {
        page.StatusCode = status;
        return page;
    }

    private static RazorComponentResult<ScreenFrame> Page(HttpContext context, OperatorResetScreen.Shown target, Dictionary<string, object?> state)
    {
        state[nameof(OperatorResetScreen.Subject)] = target;
        return ScreenResult.Of(context, typeof(OperatorResetScreen), OperatorResetScreen.Title, state);
    }
}
