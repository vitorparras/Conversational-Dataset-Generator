using Core.Host.Domains;

namespace Core.Host.Endpoints;

/// <summary>Who works on the grants and where: the desk, the domain of work, which the gate chose, and the curator of the session.</summary>
internal sealed record GrantScope(GrantDesk Desk, string Domain, long Curator)
{
    /// <summary>The scope of the request; none with no desk, no domain of work or no session, and the route then answers as to an address that leads nowhere.</summary>
    internal static GrantScope? Of(HttpContext context, GrantDesk? desk) =>
        desk is not null && context.Features.Get<ScreenReach>()?.Active is { } domain && RequestReader.SessionOf(context) is { } curator ? new GrantScope(desk, domain, curator) : null;

    /// <summary>The scope and the grant of the identifier given, if it is one of the list of the domain and in force; none otherwise.</summary>
    internal static async Task<GrantTarget?> TargetAsync(HttpContext context, GrantDesk? desk, long id)
    {
        if (Of(context, desk) is not { } scope)
        {
            return null;
        }

        return await scope.Desk.InForceAsync(scope.Domain, scope.Curator, id, context.RequestAborted).ConfigureAwait(false) is { } line ? new GrantTarget(scope, line) : null;
    }
}

/// <summary>A grant in force of the list, and the scope it was found in.</summary>
internal sealed record GrantTarget(GrantScope Scope, GrantLine Line);
