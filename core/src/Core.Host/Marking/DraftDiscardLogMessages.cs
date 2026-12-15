using System.Diagnostics.CodeAnalysis;

namespace Core.Host.Marking;

/// <summary>What the discard of the drafts tells: only the type of a failure, never whose draft nor what it held.</summary>
[SuppressMessage("ApiDesign", "RS0030", Justification = "The generated bodies are the one sanctioned caller of ILogger.Log.")]
internal static partial class DraftDiscardLogMessages
{
    [LoggerMessage(EventId = 381, Level = LogLevel.Warning, Message = "Os rascunhos de anotação vencidos não foram descartados, falha {FailureType}; a próxima rodada tenta de novo")]
    internal static partial void DraftsNotDiscarded(this ILogger logger, string failureType);
}
