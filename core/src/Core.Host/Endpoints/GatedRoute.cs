namespace Core.Host.Endpoints;

/// <summary>
/// What the gates answer a JSON route of a session before it runs, declared on the route so that its description is whole: a problem of 401 with no live session,
/// and one of 403 to a person whose password another person set.
/// </summary>
internal static class GatedRoute
{
    internal static RouteHandlerBuilder Gated(this RouteHandlerBuilder route) =>
        route.ProducesProblem(StatusCodes.Status401Unauthorized).ProducesProblem(StatusCodes.Status403Forbidden);
}
