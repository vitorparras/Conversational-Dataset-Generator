using System.Diagnostics.CodeAnalysis;

namespace Core.Host.Endpoints;

/// <summary>What the form of annotation tells the log: only the type of a failure, never whose draft nor what it held.</summary>
[SuppressMessage("ApiDesign", "RS0030", Justification = "The generated bodies are the one sanctioned caller of ILogger.Log.")]
internal static partial class MarkingFormLogMessages
{
    [LoggerMessage(EventId = 382, Level = LogLevel.Warning, Message = "O rascunho de anotação não foi encerrado depois da gravação, falha {FailureType}")]
    internal static partial void DraftNotEnded(this ILogger logger, string failureType);
}
