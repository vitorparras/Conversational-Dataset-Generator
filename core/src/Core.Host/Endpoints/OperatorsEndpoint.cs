using Core.Host.Operators;
using Core.Persistence.People;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The route of a session that deactivates a person; a person is made and a password reset by the screens. It is done by the person of the session, who is the author of
/// the event. The gate of the screens lets only the administration function reach it and answers anyone else as a route that does not exist (policy 006). With no database
/// declared the host cannot, and says so.
/// </summary>
internal static class OperatorsEndpoint
{
    internal const string Route = "/people";

    private const string NotAdministrator = "Só quem tem a função Administração técnica desativa uma pessoa; nada foi gravado.";

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        _ = Refusals(endpoints.MapPost(Route + "/{id}/deactivate", DeactivateAsync).WithMetadata(OperatorScreensEndpoint.Access))
            .WithName("DeactivatePerson")
            .WithSummary("Desativa uma pessoa, em nome da pessoa da sessão.");
    }

    /// <summary>The answers of the act: the identifier of the person, or a refusal of the registry at the status that fits it.</summary>
    private static RouteHandlerBuilder Refusals(RouteHandlerBuilder route) =>
        route.WithTags("Pessoas")
            .Produces<OperatorMade>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .Gated();

    private static Task<IResult> DeactivateAsync(long id, [FromServices] OperatorAdministration? staff, HttpContext context) =>
        ActAsync(staff, context, async (administration, author) =>
            Of(await administration.DeactivateAsync(author, id, context.RequestAborted), id));

    /// <summary>Runs the act as the person of the session. The gate answered 404 to whoever lacks the function; the 403 only defends against one withdrawn after it.</summary>
    private static async Task<IResult> ActAsync(OperatorAdministration? staff, HttpContext context, Func<OperatorAdministration, long, Task<IResult>> act)
    {
        if (staff is null)
        {
            return Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        return RequestReader.SessionOf(context) is { } author && await staff.IsAdministratorAsync(author, context.RequestAborted)
            ? await act(staff, author)
            : OperatorAnswer.Forbidden(NotAdministrator);
    }

    private static IResult Of(PersonResult result, long id) =>
        result.Outcome == PersonOutcome.Done ? Results.Ok(new OperatorMade(id)) : OperatorAnswer.Of(result);
}
