using System.Security.Cryptography;
using Core.Host.Screens;

namespace Core.Host.Endpoints;

/// <summary>
/// Stands outside every gate and every route and answers a request for a page whose handling failed with 500 on the base page (decision 0051), never with the
/// detail of the failure: its message and its stack may carry text of a request or of the database. The log names only the kind of failure, as the end of the
/// process does. A form with too many fields is refused in writing too, with 413. Any other request whose answer has not begun gets 500 with no body. Both keep the headers the transport writes as the answer starts. An answer
/// already begun keeps the failure as it was, and the server ends it.
/// </summary>
internal static class ScreenFailure
{
    internal static void Use(IApplicationBuilder app) =>
        _ = app.Use(async (context, next) =>
        {
            try
            {
                await next(context).ConfigureAwait(false);
            }
            catch (BadHttpRequestException refused) when (refused is { InnerException: InvalidDataException } && !context.Response.HasStarted)
            {
                context.Response.Clear();
                context.Response.StatusCode = refused.StatusCode;
                if (refused.StatusCode == StatusCodes.Status413PayloadTooLarge && SessionGate.AsksForPage(context.Request))
                {
                    await ScreenResult.TooManyFields(context).ExecuteAsync(context).ConfigureAwait(false);
                }
            }
            catch (Exception failure) when (Unhandled(context, failure))
            {
                var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(ScreenFailure));
                context.Response.Clear();
                if (!SessionGate.AsksForPage(context.Request))
                {
                    logger.RequestFailed(failure.GetType().FullName);
                    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
                    return;
                }

                var reference = Convert.ToHexString(RandomNumberGenerator.GetBytes(4));
                logger.ScreenFailed(failure.GetType().FullName, reference);
                await ScreenResult.Failure(context, reference).ExecuteAsync(context).ConfigureAwait(false);
            }
        });

    /// <summary>A failure the host answers: a failure of the request itself, whose answer has not begun.</summary>
    private static bool Unhandled(HttpContext context, Exception failure) =>
        FailureOfTheRequest(failure, context.RequestAborted) && !context.Response.HasStarted;

    /// <summary>
    /// One the process can still report. A request the server refused as malformed keeps its own status, and one the browser gave up on is no failure of the page.
    /// </summary>
    private static bool FailureOfTheRequest(Exception failure, CancellationToken aborted) =>
        ServingFailure.CanReport(failure) && failure is not BadHttpRequestException && !aborted.IsCancellationRequested;
}
