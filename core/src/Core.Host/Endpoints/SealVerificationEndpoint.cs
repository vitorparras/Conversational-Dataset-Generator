using System.Globalization;
using Core.Persistence.Custody.Verification;
using Microsoft.AspNetCore.Mvc;
using Npgsql;

namespace Core.Host.Endpoints;

/// <summary>
/// Verifies the chain of custody against the seal whoever operates brings, in its form in text, and says what that verification protects in the situation the installation declared.
/// A text that is not a seal is refused with 400, and a body above 1 KiB with 413, before anything runs. A session that already asked within the window of <see cref="VerificationLimit" /> is
/// refused with 429, with the time to wait, before the chain is read. A route of a live session, reached by the functions that reach the reading of the last verification (policy 006).
/// </summary>
internal static class SealVerificationEndpoint
{
    private const long BodyLimitInBytes = 1024;

    internal static void Map(IEndpointRouteBuilder endpoints) =>
        _ = endpoints.MapPost(ChainVerificationEndpoint.Route, VerifyAsync)
            .WithMetadata(new RequestSizeLimitAttribute(BodyLimitInBytes), ChainVerificationEndpoint.Access)
            .WithName("VerifySeal")
            .WithTags("Custódia")
            .WithSummary("Verifica a cadeia de custódia contra o selo trazido em texto e diz o que essa verificação protege.")
            .Produces<SealVerificationShown>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .Produces(StatusCodes.Status404NotFound)
            .Gated();

    /// <summary>With no database declared, or one that cannot be read, the answer is 503: the chain was not compared with anything.</summary>
    private static async Task<IResult> VerifyAsync([FromBody] SealAsked asked, HttpContext context, [AsParameters] ChainSources sources, CancellationToken cancellationToken)
    {
        var (verification, declared, _, time, loggers, _) = sources;
        var reading = ChainSeal.Read(asked.Seal);
        if (reading.Seal is not { } seal)
        {
            return Results.Problem(
                reading.Refusal, statusCode: StatusCodes.Status400BadRequest, extensions: new Dictionary<string, object?> { ["field"] = "seal", ["problem"] = reading.Problem.ToString() });
        }

        var outcome = await ChainState.VerifyAsync(sources, SessionCookie.Read(context.Request), seal, cancellationToken);
        if (outcome.WaitSeconds is { } seconds)
        {
            return TooSoon(context, seconds);
        }

        if (outcome.Done is not { Seal: { } standing } done)
        {
            return Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        try
        {
            var last = declared.Situation == SealSituation.Manual && verification.SealReader is { } reader ? await reader.LastAsync(cancellationToken) : null;
            return Results.Ok(SealVerificationShown.Of(done, standing, declared.Situation, SealAge.Warning(declared.Situation, last, time.GetUtcNow())));
        }
        catch (Exception unreadable) when (unreadable is NpgsqlException or InvalidOperationException or TimeoutException)
        {
            loggers.CreateLogger(nameof(SealVerificationEndpoint)).SealDateUnreadable(unreadable.GetType().Name);
            return Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    /// <summary>The extension of the 429 that carries the seconds the header <c>Retry-After</c> carries, for a client that reads only the body.</summary>
    private const string RetryAfterSeconds = "retryAfterSeconds";

    private static IResult TooSoon(HttpContext context, int seconds)
    {
        context.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
        var reason = $"Uma verificação contra o selo por sessão a cada {(int)VerificationLimit.Window.TotalSeconds} segundos; a cadeia não foi lida. Tente de novo em {seconds} segundos.";
        return Results.Problem(reason, statusCode: StatusCodes.Status429TooManyRequests, extensions: new Dictionary<string, object?> { [RetryAfterSeconds] = seconds });
    }
}
