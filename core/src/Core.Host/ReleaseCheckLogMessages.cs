using System.Diagnostics.CodeAnalysis;
using Core.Persistence.Content.Exporting;

namespace Core.Host;

/// <summary>What the host writes about the check of the requests to export: the domain, the request, how it ended and the type of a failure, never a word of the material nor who receives it.</summary>
[SuppressMessage("ApiDesign", "RS0030", Justification = "The generated bodies are the one sanctioned caller of ILogger.Log.")]
internal static partial class ReleaseCheckLogMessages
{
    [LoggerMessage(EventId = 391, Level = LogLevel.Information, Message = "Conferência da exportação: pedido {RequestId} do domínio {DomainId}, {Outcome}")]
    internal static partial void ReleaseChecked(this ILogger logger, long requestId, int domainId, ExportCheckOutcome outcome);

    [LoggerMessage(
        EventId = 392,
        Level = LogLevel.Error,
        Message = "Conferência da exportação: o pedido {RequestId} do domínio {DomainId} espera, porque a chave mestra não foi lida ou a cadeia não gravou a leitura; nova tentativa mais tarde, cada uma após espera maior")]
    internal static partial void ReleaseCheckPutOff(this ILogger logger, long requestId, int domainId);

    [LoggerMessage(
        EventId = 393,
        Level = LogLevel.Error,
        Message = "Conferência da exportação interrompida no domínio {DomainId}: {FailureType}; o pedido segue sem resultado; nova tentativa mais tarde, cada uma após espera maior")]
    internal static partial void ReleaseCheckInterrupted(this ILogger logger, int domainId, string failureType);

    [LoggerMessage(EventId = 394, Level = LogLevel.Error, Message = "Conferência da exportação: o pedido {RequestId} do domínio {DomainId} não pôde ser conferido, falha {FailureType}")]
    internal static partial void ReleaseCheckFailed(this ILogger logger, long requestId, int domainId, string failureType);

    [LoggerMessage(EventId = 395, Level = LogLevel.Error, Message = "Conferência da exportação: os domínios não foram lidos, falha {FailureType}; nova tentativa no ciclo seguinte")]
    internal static partial void ReleaseCheckDomainsUnread(this ILogger logger, string failureType);
}
