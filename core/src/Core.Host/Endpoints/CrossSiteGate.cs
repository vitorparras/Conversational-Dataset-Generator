namespace Core.Host.Endpoints;

/// <summary>
/// Stands before every gate and answers 403, with no body, a request of any method but GET whose browser says it did not come from the host itself
/// (<c>Sec-Fetch-Site</c> other than <c>same-origin</c>), the entry included. A client that sends no such header is no browser, and goes on.
/// </summary>
internal static class CrossSiteGate
{
    internal static void Use(IApplicationBuilder app) =>
        _ = app.Use((context, next) =>
        {
            var site = context.Request.Headers["Sec-Fetch-Site"];
            if (HttpMethods.IsGet(context.Request.Method) || site.Count == 0 || site == "same-origin")
            {
                return next(context);
            }

            AccessLogMessages.Refused(context, AccessRefusal.CrossSite);
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        });
}
