using System.Diagnostics.CodeAnalysis;

namespace Core.Host.Domains;

/// <summary>What the host writes of the daily warning of grants ending: that a round failed and the type of the failure; never a person, a domain nor the text of the failure.</summary>
[SuppressMessage("ApiDesign", "RS0030", Justification = "The generated bodies are the one sanctioned caller of ILogger.Log.")]
internal static partial class GrantEndingLogMessages
{
    [LoggerMessage(EventId = 366, Level = LogLevel.Warning, Message = "O aviso de concessões perto do fim não rodou, falha {FailureType}; a próxima rodada tenta de novo")]
    internal static partial void EndingNoticeFailed(this ILogger logger, string failureType);
}
