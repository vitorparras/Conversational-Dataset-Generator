using System.Diagnostics.CodeAnalysis;
using Core.Persistence.Content.Exporting;

namespace Core.Host;

/// <summary>What the host writes about the productions of the exports: the domain, the production, how it ended and the type of a failure, never a word of the material nor who receives it.</summary>
[SuppressMessage("ApiDesign", "RS0030", Justification = "The generated bodies are the one sanctioned caller of ILogger.Log.")]
internal static partial class ReleaseProductionLogMessages
{
    [LoggerMessage(EventId = 396, Level = LogLevel.Information, Message = "Produção da exportação: produção {RunId} do domínio {DomainId}, {Outcome}, parada em {StoppedAt}")]
    internal static partial void ReleaseProductionEnded(this ILogger logger, long runId, int domainId, ExportRunOutcome outcome, ExportRunCheck? stoppedAt);

    [LoggerMessage(
        EventId = 397,
        Level = LogLevel.Error,
        Message = "Produção da exportação: a produção {RunId} do domínio {DomainId} espera, porque a cadeia não confere ou não gravou, o selo não pôde ser feito ou registrado, ou a chave mestra ou um rótulo dela não foi lido; nova tentativa mais tarde, cada uma após espera maior")]
    internal static partial void ReleaseProductionPutOff(this ILogger logger, long runId, int domainId);

    [LoggerMessage(
        EventId = 398,
        Level = LogLevel.Error,
        Message = "Produção da exportação interrompida no domínio {DomainId}: {FailureType}; nada foi produzido; nova tentativa mais tarde, cada uma após espera maior")]
    internal static partial void ReleaseProductionInterrupted(this ILogger logger, int domainId, string failureType);

    [LoggerMessage(EventId = 399, Level = LogLevel.Error, Message = "Produção da exportação: a produção {RunId} do domínio {DomainId} não pôde ser conferida, falha {FailureType}")]
    internal static partial void ReleaseProductionFailed(this ILogger logger, long runId, int domainId, string failureType);
}
