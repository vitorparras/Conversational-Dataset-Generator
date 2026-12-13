using Core.Host.Screens;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Core.Host.Endpoints;

/// <summary>
/// The domain the screens work in: its name, which the pages say, and its identifier, which the server asks by. It is the one the screen gate chose for the request, never the first
/// granted, and every screen of a domain resolves it here. A form of such a screen posts the domain of its page in <see cref="Field"/>, and the gate does not do an act whose page
/// was of another domain, as when the domain was changed in another tab of the same session.
/// </summary>
internal sealed record ActiveDomain(string Name, int Id)
{
    /// <summary>The hidden field of a form that carries the domain of the page it was shown in.</summary>
    internal const string Field = "dominio-da-pagina";

    /// <summary>The domain of work of whoever entered, as the screen gate chose it, with its identifier; none when no domain is granted or the name is of no domain.</summary>
    /// <param name="context">The request, which carries what the gate read.</param>
    /// <param name="idOf">The identifier of the domain of the name given, as the desk of the screen reads it; none when no domain has the name.</param>
    internal static async Task<ActiveDomain?> OfAsync(HttpContext context, Func<string, CancellationToken, Task<int?>> idOf)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(idOf);
        var granted = context.Features.Get<ScreenReach>()?.Active;
        return granted is not null && await idOf(granted, context.RequestAborted).ConfigureAwait(false) is { } id ? new ActiveDomain(granted, id) : null;
    }

    /// <summary>Whether the request posts a form whose page names a domain other than the one of work; a form that names none is the act of the domain of work.</summary>
    internal static async Task<bool> PostedElsewhereAsync(HttpContext context, string? active) =>
        IsPlainForm(context.Request) && await RequestReader.FormAsync(context).ConfigureAwait(false) is { } form && form.TryGetValue(Field, out var page)
        && !string.Equals(page.ToString(), active, StringComparison.Ordinal);

    // A multipart body is read as a stream by its own route, the sending of a batch: reading it here would spend it and buffer the file.
    private static bool IsPlainForm(HttpRequest request) =>
        request.ContentType?.StartsWith("application/x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>The answer to an act posted from the page of another domain, with 409: nothing was done, and in which domain the person works now.</summary>
    internal static RazorComponentResult<ScreenFrame> Changed(HttpContext context)
    {
        var page = ScreenResult.Of(context, typeof(DomainChangedScreen), DomainChangedScreen.Title);
        page.StatusCode = StatusCodes.Status409Conflict;
        return page;
    }
}
