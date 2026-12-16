using Core.Host.Operators;
using Core.Host.Screens;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Core.Platform.Sessions;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The pages of the entry and of the exit, which a browser walks through with forms and not with JSON: the entry page and its form (open, because it makes the session),
/// the exit (behind the gate, because it ends one) and the first page after the entry. A refusal is the same page again with the name typed and never the password,
/// whatever its cause, except a right password the chain was too busy to record, which is the same page with 503 and a notice that nothing was refused;
/// a success and an exit take the browser on with 303. The password is read from the body of the post and goes to the store of credentials, nowhere else.
/// A success goes back to the path the gate kept (#493) when it is local, and to the start otherwise; a session that expired is said above the form.
/// </summary>
internal static class EntryPageEndpoint
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        _ = endpoints.MapGet(ScreenPaths.SignIn, ShowAsync).WithMetadata(new SessionOpen("the page that makes the session"));
        _ = endpoints.MapPost(ScreenPaths.SignIn, EnterAsync).WithMetadata(new SessionOpen("the form that makes the session"));
        _ = endpoints.MapPost(ScreenPaths.SignOut, Leave).WithMetadata(ScreenAccess.BeforeChange);
        _ = endpoints.MapGet(ScreenPaths.Home, StartAsync).WithMetadata(ScreenAccess.Everyone);
    }

    private static async Task<IResult> ShowAsync(HttpContext context, [FromServices] SignIn? signIn, [FromServices] FirstOperatorOffer offer) =>
        signIn is null
            ? Results.StatusCode(StatusCodes.Status503ServiceUnavailable)
            : await PageAsync(context, offer, name: null, EntryNotice.None, LocalPath(context.Request.Query[SignInScreen.ReturnField].ToString()));

    /// <summary>With no database declared there is nobody to enter, and the answer says it is the host that cannot, as the route of JSON does.</summary>
    private static async Task<IResult> EnterAsync(HttpContext context, [FromServices] SignIn? signIn, [FromServices] FirstOperatorOffer offer)
    {
        if (signIn is null)
        {
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        var form = await RequestReader.FormAsync(context);
        var name = form?[SignInScreen.NameField].ToString() ?? string.Empty;
        var password = form?[SignInScreen.SecretField].ToString() ?? string.Empty;
        var origin = LocalPath(form?[SignInScreen.ReturnField].ToString());
        var entry = await signIn.OpenAsync(new SignInRequest(name, password, context.Connection.RemoteIpAddress, context.Request.Headers.UserAgent.ToString()), context.RequestAborted);
        if (entry.ChainBusy)
        {
            return await PageAsync(context, offer, name, EntryNotice.Busy, origin);
        }

        if (entry.Identifier is not { } identifier)
        {
            return await PageAsync(context, offer, name, EntryNotice.Refused, origin);
        }

        SessionCookie.Issue(context.Response, identifier);
        return PageRedirect.Of(context, origin ?? ScreenPaths.Home);
    }

    /// <summary>
    /// The way back when it stays on this host: one slash, not followed by another nor by a backslash, which a browser reads as a host; and only the printable ASCII an escaped
    /// address has, so nothing reaches the header that could break it.
    /// </summary>
    private static string? LocalPath(string? path) =>
        path is "/" or ['/', not ('/' or '\\'), ..] && path.All(character => character is > ' ' and < '\u007f') ? path : null;

    /// <summary>The notice the page shows above the form: none, the refusal of the entry, or the chain too busy to record a right password.</summary>
    private enum EntryNotice
    {
        None,
        Refused,
        Busy,
    }

    /// <summary>The page of the entry; it says the session expired when the browser still presents one that passed a limit, and not one ended by other means; showing it uses no session.</summary>
    private static async Task<IResult> PageAsync(HttpContext context, FirstOperatorOffer offer, string? name, EntryNotice notice, string? origin)
    {
        var unregistered = await offer.OpenAsync(context.RequestAborted);
        var expired = context.RequestServices.GetRequiredService<SessionStore>().HasExpired(SessionCookie.Read(context.Request));
        var screen = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(SignInScreen.Name)] = name,
            [nameof(SignInScreen.Refused)] = notice == EntryNotice.Refused,
            [nameof(SignInScreen.Unavailable)] = notice == EntryNotice.Busy,
            [nameof(SignInScreen.Unregistered)] = unregistered,
            [nameof(SignInScreen.Expired)] = expired,
            [nameof(SignInScreen.Origin)] = origin,
        };
        var page = ScreenResult.Of(context, typeof(SignInScreen), SignInScreen.Title, screen);
        if (notice == EntryNotice.Busy)
        {
            page.StatusCode = StatusCodes.Status503ServiceUnavailable;
        }

        return page;
    }

    private static IResult Leave(HttpContext context, [FromServices] SessionStore sessions)
    {
        sessions.Close(SessionCookie.Read(context.Request));
        SessionCookie.Clear(context.Response);
        return PageRedirect.Of(context, ScreenPaths.SignIn);
    }

    /// <summary>The start, with the grants of the one who entered; with no source of grants, or no session, none.</summary>
    private static async Task<RazorComponentResult<ScreenFrame>> StartAsync(
        HttpContext context, [FromServices] DomainGrants? source, [FromServices] WorkList? work, [FromServices] DomainListing? listing)
    {
        var grants = RequestReader.SessionOf(context) is { } person && source is not null
            ? await source.OwnAsync(person, context.RequestAborted).ConfigureAwait(false)
            : Array.Empty<PersonGrant>();
        var screen = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(HomeScreen.Grants)] = grants,
            [nameof(HomeScreen.Work)] = work is not null && listing is not null ? await ToDoAsync(context, grants, work, listing).ConfigureAwait(false) : null,
        };
        return ScreenResult.Of(context, typeof(HomeScreen), "Início", screen);
    }

    // Only for who annotates in the domain of work: to any other function the start says nothing of items to do.
    private static async Task<WorkTotals?> ToDoAsync(HttpContext context, IReadOnlyList<PersonGrant> grants, WorkList work, DomainListing listing)
    {
        var domain = await ActiveDomain.OfAsync(context, (name, token) => GrantedDomains.IdOfAsync(listing, name, token)).ConfigureAwait(false);
        return domain is not null && grants.Any(grant => grant is { RevokedAt: null, Expired: false } && grant.Function == PersonFunctions.Annotation && grant.Domain == domain.Name)
            ? await work.TotalsAsync(domain.Id, RequestReader.ReaderOf(context), context.RequestAborted).ConfigureAwait(false)
            : null;
    }
}
