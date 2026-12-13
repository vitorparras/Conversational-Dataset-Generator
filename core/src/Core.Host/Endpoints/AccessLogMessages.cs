using System.Diagnostics.CodeAnalysis;
using Core.Persistence.Custody;

namespace Core.Host.Endpoints;

/// <summary>What the gates write of a request they refuse: the reason, the method and the template of the route, never the path asked, the person, the address or the network origin.</summary>
[SuppressMessage("ApiDesign", "RS0030", Justification = "The generated bodies are the one sanctioned caller of ILogger.Log.")]
internal static partial class AccessLogMessages
{
    [LoggerMessage(EventId = 361, Level = LogLevel.Warning, Message = "Acesso negado: {Reason}, {Method} {Route}")]
    internal static partial void AccessRefused(this ILogger logger, AccessRefusal reason, string method, string route);

    [LoggerMessage(EventId = 366, Level = LogLevel.Warning, Message = "Recusa fora da cadeia: {Outcome}, {Reason} {Route}")]
    internal static partial void RefusalNotRecorded(this ILogger logger, CustodyOutcome outcome, AccessRefusal reason, string route);
}
