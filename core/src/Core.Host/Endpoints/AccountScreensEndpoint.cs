using Core.Host.Operators;
using Core.Host.Screens;
using Core.Persistence.Domains;
using Core.Platform.Sessions;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The pages of the own account, which every one who entered opens (#597, #598): the account with the open sessions, the change of the own password and the
/// confirmations of ending one session or all the others, each on a page of its own (decision 0051). The person is the one the session names, never one the
/// request says; a session is pointed at by the identifier of the list, never by the one of the session. The passwords go from the form to the change and
/// nowhere else: never back to the page, to the address or to the log. An act done takes the browser back to the account with 303, which says what was done.
/// </summary>
internal static class AccountScreensEndpoint
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        AccountEmailEndpoint.Map(endpoints);
        _ = endpoints.MapGet(ScreenPaths.Account, ShowAsync).WithMetadata(ScreenAccess.Everyone);
        _ = endpoints.MapGet(ScreenPaths.AccountChange, AskPassword).WithMetadata(ScreenAccess.BeforeChange);
        _ = endpoints.MapPost(ScreenPaths.AccountChange, ChangePasswordAsync).WithMetadata(ScreenAccess.BeforeChange);
        _ = endpoints.MapGet(ScreenPaths.AccountEnd, ConfirmEnd).WithMetadata(ScreenAccess.Everyone);
        _ = endpoints.MapPost(ScreenPaths.AccountEnd, EndAsync).WithMetadata(ScreenAccess.Everyone);
        _ = endpoints.MapGet(ScreenPaths.AccountEndOthers, ConfirmEndOthers).WithMetadata(ScreenAccess.Everyone);
        _ = endpoints.MapPost(ScreenPaths.AccountEndOthers, EndOthers).WithMetadata(ScreenAccess.Everyone);
    }

    /// <summary>The account, with what the last act did when the notice it left says so: the act and a count, never anything of a password, and never from the address.</summary>
    private static async Task<RazorComponentResult<ScreenFrame>> ShowAsync(HttpContext context, [FromServices] SessionStore sessions)
    {
        if (Of(context, sessions) is not { } open || RequestReader.SessionOf(context) is not { } person)
        {
            return ScreenResult.NotFound(context);
        }

        var grants = context.RequestServices.GetService<DomainGrants>() is { } source ? await source.OwnAsync(person, context.RequestAborted) : Array.Empty<PersonGrant>();
        var notice = AccountNotice.Take(context);
        var screen = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(AccountScreen.Sessions)] = open,
            [nameof(AccountScreen.Grants)] = grants,
            [nameof(AccountScreen.Done)] = notice?.Done,
            [nameof(AccountScreen.Ended)] = notice?.Ended ?? 0,
        };
        return ScreenResult.Of(context, typeof(AccountScreen), AccountScreen.Title, screen);
    }

    private static RazorComponentResult<ScreenFrame> AskPassword(HttpContext context) => PasswordPage(context, PasswordScreen.Problem.None);

    private static async Task<IResult> ChangePasswordAsync(HttpContext context, [FromServices] PasswordChange? change)
    {
        var sessions = context.RequestServices.GetRequiredService<SessionStore>();
        var identifier = SessionCookie.Read(context.Request);
        if (change is null || sessions.Resolve(identifier) is not { } account)
        {
            return ScreenResult.Unavailable(context);
        }

        var form = await RequestReader.FormAsync(context);
        if (Typed(form, PasswordScreen.RepeatField) != Typed(form, PasswordScreen.ReplacementField))
        {
            return PasswordPage(context, PasswordScreen.Problem.Mismatch);
        }

        var who = new PasswordChangeRequest(account, identifier, context.Connection.RemoteIpAddress);
        return Answer(context, await change.ChangeAsync(who, Typed(form, PasswordScreen.CurrentField), Typed(form, PasswordScreen.ReplacementField), context.RequestAborted));
    }

    private static string Typed(IFormCollection? form, string field) => form is null ? string.Empty : form[field].ToString();

    private static IResult Answer(HttpContext context, PasswordChangeResult result) => result.Outcome switch
    {
        PasswordChangeOutcome.Changed => Back(context, AccountScreen.ChangeDone, result.SessionsEnded),
        PasswordChangeOutcome.EmptyReplacement => PasswordPage(context, PasswordScreen.Problem.EmptyReplacement),
        PasswordChangeOutcome.WeakReplacement => PasswordPage(context, PasswordScreen.Problem.WeakReplacement),
        PasswordChangeOutcome.Refused => PasswordPage(context, PasswordScreen.Problem.Refused),
        PasswordChangeOutcome.NotWritten => PasswordPage(context, PasswordScreen.Problem.NotWritten),
        _ => throw new ArgumentOutOfRangeException(nameof(result), result.Outcome, "The change ended in a way the page does not answer."),
    };

    private static RazorComponentResult<ScreenFrame> PasswordPage(HttpContext context, PasswordScreen.Problem problem) =>
        ScreenResult.Of(context, typeof(PasswordScreen), PasswordScreen.Title, new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(PasswordScreen.Shown)] = problem,
            [nameof(PasswordScreen.Expired)] = context.Features.Get<ScreenReach>()?.PasswordExpired == true,
        });

    /// <summary>The confirmation of ending one session, which names it by when it began and when it was last used; a session not offered by the list is an address that leads nowhere.</summary>
    private static RazorComponentResult<ScreenFrame> ConfirmEnd(HttpContext context, [FromServices] SessionStore sessions, [FromQuery(Name = SessionEndScreen.SessionField)] string? listed)
    {
        var chosen = Offered(context, sessions, listed);
        return chosen is null
            ? ScreenResult.NotFound(context)
            : ScreenResult.Of(context, typeof(SessionEndScreen), SessionEndScreen.OneTitle, new Dictionary<string, object?>(StringComparer.Ordinal) { [nameof(SessionEndScreen.Session)] = chosen });
    }

    /// <summary>
    /// Ends the session the form names, which only a session the list offers can be: the current one, one of another person and one that is gone
    /// are answered as an address that leads nowhere.
    /// </summary>
    private static async Task<IResult> EndAsync(HttpContext context, [FromServices] SessionStore sessions)
    {
        var form = await RequestReader.FormAsync(context);
        var chosen = Offered(context, sessions, form?[SessionEndScreen.SessionField].ToString());
        return chosen is not null && RequestReader.SessionOf(context) is { } account && sessions.CloseListed(account, chosen.ListingId)
            ? Back(context, AccountScreen.SessionsDone, 1)
            : ScreenResult.NotFound(context);
    }

    /// <summary>The session of the list that the identifier names, among the ones the list offers to end, which leaves out the current one; none when there is no such session.</summary>
    private static SessionListing? Offered(HttpContext context, SessionStore sessions, string? listed) =>
        Of(context, sessions)?.FirstOrDefault(session => !session.Current && string.Equals(session.ListingId, listed, StringComparison.Ordinal));

    private static RazorComponentResult<ScreenFrame> ConfirmEndOthers(HttpContext context, [FromServices] SessionStore sessions) =>
        ScreenResult.Of(context, typeof(SessionEndScreen), SessionEndScreen.OthersTitle, new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(SessionEndScreen.Others)] = Of(context, sessions)?.Count(session => !session.Current) ?? 0,
        });

    private static IResult EndOthers(HttpContext context, [FromServices] SessionStore sessions)
    {
        var identifier = SessionCookie.Read(context.Request);
        return sessions.Resolve(identifier) is { } account ? Back(context, AccountScreen.SessionsDone, sessions.CloseOthersOf(account, identifier)) : ScreenResult.NotFound(context);
    }

    /// <summary>The sessions of the one who entered, the current one marked and the most recently used first; none when the session is gone meanwhile.</summary>
    private static IReadOnlyList<SessionListing>? Of(HttpContext context, SessionStore sessions)
    {
        var identifier = SessionCookie.Read(context.Request);
        return sessions.Resolve(identifier) is { } account ? MostRecentFirst(sessions.ListOf(account, identifier)) : null;
    }

    /// <summary>The sessions as the page lists them: the one used most recently first, whatever the order the store keeps.</summary>
    internal static IReadOnlyList<SessionListing> MostRecentFirst(IEnumerable<SessionListing> listed) => [.. listed.OrderByDescending(session => session.LastActivity)];

    private static IResult Back(HttpContext context, string done, int ended)
    {
        AccountNotice.Issue(context.Response, done, ended);
        return PageRedirect.Of(context, ScreenPaths.Account);
    }
}
