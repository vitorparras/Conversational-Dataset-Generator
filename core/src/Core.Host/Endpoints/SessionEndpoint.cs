using Core.Platform.Sessions;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The entry (POST), the exit (DELETE) and the probe of a live session (GET) of the person at the host. The entry answers 401 only for a refusal of the credential;
/// a right password that the chain was too busy to record is answered 503 with the reason.
/// </summary>
internal static class SessionEndpoint
{
    internal const string Route = "/session";
    private const string Unavailable = "Outra gravação ocupou a cadeia de custódia e a entrada não pôde ser registrada; nada foi recusado, e a entrada pode ser repetida.";

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        _ = endpoints.MapPost(Route, EnterAsync).WithMetadata(new SessionOpen())
            .WithName("Enter")
            .WithTags("Sessão")
            .WithSummary("Abre uma sessão com o nome e a senha; o identificador vai no cookie.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        _ = endpoints.MapDelete(Route, Leave).WithMetadata(ScreenAccess.BeforeChange)
            .WithName("Leave")
            .WithTags("Sessão")
            .WithSummary("Encerra a sessão.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        _ = endpoints.MapGet(Route, () => Results.NoContent()).WithMetadata(ScreenAccess.Everyone)
            .WithName("ProbeSession")
            .WithTags("Sessão")
            .WithSummary("Diz se a sessão do cookie está viva.")
            .Produces(StatusCodes.Status204NoContent)
            .Gated();
    }

    /// <summary>A refusal says the same whatever its cause; with no database declared there is nobody to enter, and the answer says it is the host that cannot.</summary>
    private static async Task<IResult> EnterAsync(
        [FromBody] SignInAsked asked, [FromServices] SignIn? signIn, HttpContext context, CancellationToken cancellationToken)
    {
        if (signIn is null)
        {
            return Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        var entry = await signIn.OpenAsync(new SignInRequest(asked.Name, asked.Password, context.Connection.RemoteIpAddress, context.Request.Headers.UserAgent.ToString()), cancellationToken);
        if (entry.ChainBusy)
        {
            return Results.Problem(Unavailable, statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        if (entry.Identifier is not { } identifier)
        {
            return Refused();
        }

        SessionCookie.Issue(context.Response, identifier);
        return Results.NoContent();
    }

    /// <summary>The refusal of a request with no live session or whose entry was refused, the same for every cause: 401 with the route where the entry is made.</summary>
    internal static IResult Refused() =>
        Results.Problem(statusCode: StatusCodes.Status401Unauthorized, extensions: new Dictionary<string, object?> { ["signIn"] = Route });

    private static IResult Leave(HttpContext context, [FromServices] SessionStore sessions)
    {
        sessions.Close(SessionCookie.Read(context.Request));
        SessionCookie.Clear(context.Response);
        return Results.NoContent();
    }
}
