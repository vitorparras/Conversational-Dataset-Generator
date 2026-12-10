using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// Gives a problem to an error a route that answers with problems ends with no body: it stands after the gates, so the 404 of the gate never reaches it, and acts only on an
/// endpoint that declares a problem among its answers, which no screen does.
/// </summary>
internal static class ProblemBody
{
    internal static void Use(IApplicationBuilder app) =>
        _ = app.Use(async (context, next) =>
        {
            await next(context).ConfigureAwait(false);

            // The framework writes no body when the request does not bind (400) nor when a body that announces no size reads past the limit (413).
            if (context.Response is { StatusCode: >= StatusCodes.Status400BadRequest, HasStarted: false } response && DeclaresAProblem(context.GetEndpoint()))
            {
                await Results.Problem(statusCode: response.StatusCode).ExecuteAsync(context).ConfigureAwait(false);
            }
        });

    private static bool DeclaresAProblem(Endpoint? endpoint) =>
        endpoint is not null && endpoint.Metadata.OfType<IProducesResponseTypeMetadata>().Any(produced => produced.Type == typeof(ProblemDetails));
}
