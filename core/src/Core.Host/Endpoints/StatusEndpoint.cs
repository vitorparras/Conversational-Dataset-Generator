using Core.Persistence.People;

namespace Core.Host.Endpoints;

/// <summary>
/// Answers whether the process is alive and whether it is ready, to anyone, which is what the probes of health read. The detail (the recognizer, the language service, each startup
/// check, the installation, the comparison of the server's log and the warning of the seal) goes only to a session of the technical administration or the audit, asked as the screen
/// gate asks (#632); a session of another function gets the answer of a route that does not exist.
/// </summary>
internal static class StatusEndpoint
{
    internal const string Route = "/status";

    private static readonly ScreenAccess Detail = ScreenAccess.Unlisted(PersonFunctions.Administration, PersonFunctions.Audit);

    internal static void Map(IEndpointRouteBuilder endpoints, RecognizerKind recognizer) =>
        _ = endpoints.MapGet(
            Route,
            (HttpContext context, [AsParameters] StatusSources sources) =>
                ShowAsync(context, SystemState.Status(sources, recognizer))).WithMetadata(new SessionOpen())
            .WithName("Status")
            .WithTags("Estado")
            .WithSummary("Se o processo está vivo e pronto; o detalhe só para uma sessão da administração técnica ou da auditoria.")
            .Produces<StatusResponse>()
            .Produces(StatusCodes.Status404NotFound);

    private static async Task<IResult> ShowAsync(HttpContext context, StatusResponse status)
    {
        if (RequestReader.SessionOf(context) is null)
        {
            return Results.Ok(new StatusSummary(status.Alive, status.Ready));
        }

        if ((await ScreenGate.ReachOfAsync(context)).Reaches(Detail))
        {
            return Results.Ok(status);
        }

        AccessLogMessages.Refused(context, AccessRefusal.NotReached);
        await ScreenGate.NotFoundAsync(context);
        return Results.Empty;
    }
}
