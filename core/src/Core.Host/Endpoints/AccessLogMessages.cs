using System.Diagnostics.CodeAnalysis;

namespace Core.Host.Endpoints;

/// <summary>What the gates write of a request they refuse: the reason, the method and the template of the route, never the path asked, the person, the address or the network origin.</summary>
[SuppressMessage("ApiDesign", "RS0030", Justification = "The generated bodies are the one sanctioned caller of ILogger.Log.")]
internal static partial class AccessLogMessages
{
    private const string NoRoute = "sem rota";

    /// <summary>Writes the refusal of the request of the context, for the reason given.</summary>
    internal static void Refused(HttpContext context, AccessRefusal reason) =>
        context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(AccessLogMessages))
            .AccessRefused(reason, context.Request.Method, (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? NoRoute);

    [LoggerMessage(EventId = 361, Level = LogLevel.Warning, Message = "Acesso negado: {Reason}, {Method} {Route}")]
    private static partial void AccessRefused(this ILogger logger, AccessRefusal reason, string method, string route);
}
