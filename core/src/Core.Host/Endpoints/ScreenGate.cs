using System.Diagnostics;
using Core.Host.Operators;
using Core.Host.Screens;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Core.Platform.Sessions;

namespace Core.Host.Endpoints;

/// <summary>
/// Stands after the session gate and holds to the access policy (006) every request to a route behind the session, screen, page or JSON, and every request for a page. It reads the function
/// of whoever entered from the registry, and the domains granted from the <see cref="DomainGrants"/> registered, and keeps them for the page, whose menu asks the same question; a function
/// that works in a domain is the one of the grant of the domain of work, which <see cref="ActiveOf"/> chooses. A session opened before the last revocation of a grant of
/// the person, by the screen or by the command, ends at its next request (#114).
/// A screen the function does not reach, a route that declares no access, page or not, and a page asked of a route that does not exist get one answer, from
/// <see cref="NotFoundAsync"/>: 404, with the page of an address that leads nowhere when a page was asked for and with no body otherwise, so nothing tells them apart.
/// The refusal of a route that exists, to a session, goes to the chain with the person before the answer (<see cref="RefusalRecord"/>); the log never has the person.
/// An act posted from the page of a domain other than the one of work is not done (<see cref="ActiveDomain.PostedElsewhereAsync"/>).
/// </summary>
internal static class ScreenGate
{
    internal static void Use(IApplicationBuilder app) =>
        _ = app.Use(async (context, next) =>
        {
            var endpoint = context.GetEndpoint();
            var access = endpoint?.Metadata.GetMetadata<ScreenAccess>();
            if (endpoint?.Metadata.GetMetadata<SessionOpen>() is not null || (endpoint is null && !SessionGate.AsksForPage(context.Request)))
            {
                await next(context).ConfigureAwait(false);
                return;
            }

            var reach = await ReachOfAsync(context).ConfigureAwait(false);
            if (ReferenceEquals(reach, ScreenReach.Ended))
            {
                await SessionGate.RefuseAsync(context).ConfigureAwait(false);
                return;
            }

            context.Features.Set(reach);
            if (endpoint is null || !reach.Opens(access))
            {
                await RefuseAsync(context, reach).ConfigureAwait(false);
                return;
            }

            await (await ActiveDomain.PostedElsewhereAsync(context, reach.Active).ConfigureAwait(false)
                ? ActiveDomain.Changed(context).ExecuteAsync(context)
                : next(context)).ConfigureAwait(false);
        });

    /// <summary>
    /// The answer of a route the one who entered does not reach, which is the one of <see cref="NotFoundAsync"/>; a person whose password another person set is sent to the
    /// change of the password when a page is asked for, and answered with a problem of 403 otherwise, which says what the page of the change says.
    /// </summary>
    internal static async Task RefuseAsync(HttpContext context, ScreenReach reach)
    {
        await RefusedAsync(context, ReasonOf(context, reach)).ConfigureAwait(false);
        if (!reach.PasswordExpired)
        {
            await NotFoundAsync(context).ConfigureAwait(false);
            return;
        }

        if (!SessionGate.AsksForPage(context.Request))
        {
            await Results.Problem(PasswordScreen.ExpiredText, statusCode: StatusCodes.Status403Forbidden).ExecuteAsync(context).ConfigureAwait(false);
            return;
        }

        PageRedirect.To(context.Response, ScreenPaths.AccountChange);
    }

    /// <summary>Writes a refusal as the gate does, to the log and, of a route that exists to the person of a session, to the chain, and answers nothing: a route past the gate answers itself.</summary>
    internal static Task RefusedAsync(HttpContext context, AccessRefusal reason)
    {
        LogRefusal(context, reason);
        return RecordAsync(context, reason);
    }

    /// <summary>Writes to the chain, before the answer, the refusal of a route that exists to the person of a session; a route that does not exist stays in the log alone.</summary>
    private static Task RecordAsync(HttpContext context, AccessRefusal reason) =>
        reason is AccessRefusal.NotReached or AccessRefusal.NoAccessDeclared
        && context.GetEndpoint() is RouteEndpoint { RoutePattern.RawText: { } route }
        && RequestReader.SessionOf(context) is { } subject
        && context.RequestServices.GetService<RefusalRecord>() is { } record
            ? record.RecordAsync(subject, reason, route, LogOf(context))
            : Task.CompletedTask;

    /// <summary>The one answer of an address that leads nowhere the one who entered may go.</summary>
    internal static Task NotFoundAsync(HttpContext context)
    {
        if (!SessionGate.AsksForPage(context.Request))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        }

        return ScreenResult.NotFound(context).ExecuteAsync(context);
    }

    /// <summary>Writes a refusal to the log: the reason, the method and the template of the route, never the path asked, the person, the address or the network origin.</summary>
    internal static void LogRefusal(HttpContext context, AccessRefusal reason) =>
        LogOf(context).AccessRefused(reason, context.Request.Method, (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "sem rota");

    private static ILogger LogOf(HttpContext context) => context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(ScreenGate));

    private static AccessRefusal ReasonOf(HttpContext context, ScreenReach reach) => (reach.PasswordExpired, context.GetEndpoint()) switch
    {
        (true, _) => AccessRefusal.ChangeRequired,
        (false, null) => AccessRefusal.NoRoute,
        (false, { } endpoint) when endpoint.Metadata.GetMetadata<ScreenAccess>() is null => AccessRefusal.NoAccessDeclared,
        _ => AccessRefusal.NotReached,
    };

    /// <summary>
    /// With no database declared there is no registry, so no function and no screen but the pages of everyone. A session opened before the last revocation of a grant of the person
    /// is ended here, and the reach is <see cref="ScreenReach.Ended"/>, which the gate answers as a session that ended: back to the entry.
    /// </summary>
    internal static async Task<ScreenReach> ReachOfAsync(HttpContext context)
    {
        var subject = RequestReader.SessionOf(context);
        if (subject is not { } entered || context.RequestServices.GetService<OperatorAdministration>() is not { } administration)
        {
            return ScreenReach.Nothing;
        }

        var function = await administration.Registry.ActiveFunctionOfAsync(entered, context.RequestAborted).ConfigureAwait(false);
        if (await administration.Credentials.PasswordExpiredAsync(entered, context.RequestAborted).ConfigureAwait(false))
        {
            return new ScreenReach(function, DomainGrants.None) { PasswordExpired = true };
        }

        var grants = context.RequestServices.GetService<DomainGrants>();
        var asked = Stopwatch.GetTimestamp();
        var inForce = grants is null || function is null
            ? new DomainGrantsInForce(new List<GrantedDomain>(), SinceLastCut: null)
            : await grants.InForceAsync(entered, function, context.RequestAborted).ConfigureAwait(false);
        // The time the answer took is added to how long ago the cut was, so a session opened after the cut is never taken for one opened before it.
        if (inForce.SinceLastCut is { } ago
            && context.RequestServices.GetRequiredService<SessionStore>().CloseOpenedBefore(SessionCookie.Read(context.Request), ago + Stopwatch.GetElapsedTime(asked)))
        {
            return ScreenReach.Ended;
        }

        var granted = inForce.Domains;
        var (active, changed) = ActiveOf(context, granted);
        var held = active is not null && PersonFunctions.HoldsADomain(function) ? active.Function : function;
        var unread = await administration.Notices.UnreadCountAsync(entered, context.RequestAborted).ConfigureAwait(false);
        return new ScreenReach(held, granted.Select(grant => grant.Name).ToList()) { Unread = unread, Active = active?.Name, Changed = changed };
    }

    /// <summary>
    /// The domain of work: the one the selector sends, if granted, which the session keeps from then on; else the one the session kept, while it is granted; else the first granted.
    /// A domain not granted changes nothing. Whether the selector changed it: choosing the domain already of work changes nothing.
    /// </summary>
    private static (GrantedDomain? Active, bool Changed) ActiveOf(HttpContext context, IReadOnlyList<GrantedDomain> granted)
    {
        var sessions = context.RequestServices.GetRequiredService<SessionStore>();
        var identifier = SessionCookie.Read(context.Request);
        var kept = sessions.DomainOf(identifier);
        var before = granted.FirstOrDefault(grant => string.Equals(grant.Name, kept, StringComparison.Ordinal)) ?? (granted.Count > 0 ? granted[0] : null);
        var asked = context.Request.Query[DomainPicker.Field].ToString();
        if (granted.FirstOrDefault(grant => string.Equals(grant.Name, asked, StringComparison.Ordinal)) is { } chosen)
        {
            sessions.Choose(identifier, chosen.Name);
            return (chosen, !string.Equals(chosen.Name, before?.Name, StringComparison.Ordinal));
        }

        return (before, false);
    }
}
