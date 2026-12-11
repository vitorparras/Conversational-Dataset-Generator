using Core.Host.Endpoints;
using Microsoft.AspNetCore.CookiePolicy;

namespace Core.Host;

/// <summary>
/// What the host asks of the browser: a cookie that travels only on the encrypted channel and, on every answer, that the browser come back only on it, load nothing
/// from another origin, let no page frame this one, never guess the kind of a content, send no address onward and keep no answer in a cache.
/// </summary>
internal static class TransportSecurity
{
    /// <summary>A year in seconds, which is what a browser keeps the rule for.</summary>
    private const string HstsValue = "max-age=31536000";

    private const string ContentPolicy =
        "default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self'; img-src 'self'; form-action 'self'; base-uri 'none'; frame-ancestors 'none'";

    /// <summary>Every cookie the host issues is marked <c>Secure</c> and out of reach of scripts.</summary>
    internal static void CookiePolicy(CookiePolicyOptions options)
    {
        options.Secure = CookieSecurePolicy.Always;
        options.HttpOnly = HttpOnlyPolicy.Always;
    }

    /// <summary>The cookie policy, the headers and the refusal of an act from another site, before any route.</summary>
    internal static void Map(IApplicationBuilder app)
    {
        _ = app.UseCookiePolicy();
        Headers(app);
        CrossSiteGate.Use(app);
    }

    /// <summary>The headers, written as the answer starts, so that an answer a later step cleared and wrote again carries them as well.</summary>
    internal static void Headers(IApplicationBuilder app) =>
        _ = app.Use((context, next) =>
        {
            context.Response.OnStarting(() =>
            {
                var headers = context.Response.Headers;
                headers.StrictTransportSecurity = HstsValue;
                headers.ContentSecurityPolicy = ContentPolicy;
                headers.XContentTypeOptions = "nosniff";
                headers["Referrer-Policy"] = "no-referrer";
                headers.CacheControl = "no-store";
                return Task.CompletedTask;
            });
            return next(context);
        });
}
