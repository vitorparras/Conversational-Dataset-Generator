using System.Diagnostics.CodeAnalysis;
using Core.Persistence.Ingestion;

namespace Core.Host.Submissions;

/// <summary>What the host writes about a submission that could not be tidied: the batch, the domain and how the closing ended, never a byte of the file, a name or the origin.</summary>
[SuppressMessage("ApiDesign", "RS0030", Justification = "The generated bodies are the one sanctioned caller of ILogger.Log.")]
internal static partial class SubmissionLogMessages
{
    [LoggerMessage(
        EventId = 350,
        Level = LogLevel.Error,
        Message = "Lote {Batch} do domínio {Domain} ficou aberto com os itens gravados: a rejeição terminou em {Outcome}; quem administra o servidor decide o que fazer com ele")]
    internal static partial void BatchLeftOpen(this ILogger logger, long batch, int domain, BatchOutcome outcome);

    [LoggerMessage(
        EventId = 351,
        Level = LogLevel.Error,
        Message = "Lote {Batch}: o passo {Step} falhou no item da posição {Position}; nenhum item foi gravado")]
    internal static partial void StepFailed(this ILogger logger, long batch, string step, int position);

    [LoggerMessage(
        EventId = 352,
        Level = LogLevel.Error,
        Message = "Lote {Batch}: a troca falhou no passo {Step} antes de gravar o item da posição {Position}, pelo motivo {Reason}; o lote é rejeitado")]
    internal static partial void SwapFailed(this ILogger logger, long batch, string step, int position, string reason);
}
