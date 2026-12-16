using Core.Platform.Sessions;

namespace Core.Host.Endpoints;

/// <summary>
/// The one place that reads what a request carries for a route of a screen: the form, which is nothing when the body is not a form instead of a failure, and the session
/// the cookie names. A route never reads the body or the store by hand, so that a request with another kind of body is answered by the route and never breaks it.
/// </summary>
internal static class RequestReader
{
    /// <summary>The form the request carries, read with the token of the request, or nothing when the body is not a form; one past the limits of the host is refused with 413, and one that
    /// is malformed with 400.</summary>
    internal static Task<IFormCollection?> FormAsync(HttpContext context) => FormAsync(context, context.RequestAborted);

    /// <summary>The form the request carries, as the one above, refused with 408 when the body has not arrived whole within the time given.</summary>
    internal static async Task<IFormCollection?> FormAsync(HttpContext context, TimeSpan within, TimeProvider time)
    {
        using var late = new CancellationTokenSource(within, time);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(late.Token, context.RequestAborted);
        try
        {
            return await FormAsync(context, either.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException stopped) when (late.IsCancellationRequested)
        {
            throw new BadHttpRequestException("The form did not arrive in time.", StatusCodes.Status408RequestTimeout, stopped);
        }
    }

    private static async Task<IFormCollection?> FormAsync(HttpContext context, CancellationToken cancellationToken)
    {
        try
        {
            return CarriesForm(context.Request) ? await context.Request.ReadFormAsync(cancellationToken).ConfigureAwait(false) : null;
        }
        catch (InvalidDataException past) when (past.Message.EndsWith("exceeded.", StringComparison.Ordinal))
        {
            // The framework tells a limit from a malformed body by nothing but these words.
            throw new BadHttpRequestException("The form is past the limits of the host.", StatusCodes.Status413PayloadTooLarge, past);
        }
        catch (InvalidDataException malformed)
        {
            throw new BadHttpRequestException("The form is malformed.", StatusCodes.Status400BadRequest, malformed);
        }
    }

    /// <summary>Whether the body of the request is a form; the only question about the body that is not a read.</summary>
    internal static bool CarriesForm(HttpRequest request) => request.HasFormContentType;

    /// <summary>The person the session of the cookie belongs to, which this use keeps alive, or nothing when there is no cookie or the store does not know it.</summary>
    internal static long? SessionOf(HttpContext context) =>
        context.RequestServices.GetRequiredService<SessionStore>().Resolve(SessionCookie.Read(context.Request));

    /// <summary>The person of the session of a screen the gate let through, which always has one.</summary>
    internal static long ReaderOf(HttpContext context) => SessionOf(context) ?? throw new InvalidOperationException("A screen of a domain is reached only with a session.");
}
