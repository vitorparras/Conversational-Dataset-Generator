using System.Diagnostics.CodeAnalysis;

namespace Core.Host.Domains;

/// <summary>
/// What the host writes of the daily round of the grants ending: that the warning or the removal failed and the type of the failure, and how many grants had nobody to warn; never a person, a domain nor the
/// text of the failure.
/// </summary>
[SuppressMessage("ApiDesign", "RS0030", Justification = "The generated bodies are the one sanctioned caller of ILogger.Log.")]
internal static partial class GrantEndingLogMessages
{
    [LoggerMessage(EventId = 378, Level = LogLevel.Warning, Message = "O aviso de concessões perto do fim não rodou, falha {FailureType}; a próxima rodada tenta de novo")]
    internal static partial void EndingNoticeFailed(this ILogger logger, string failureType);

    [LoggerMessage(EventId = 379, Level = LogLevel.Warning, Message = "As atribuições de concessões vencidas não foram removidas, recusa {Refusal}; a próxima rodada tenta de novo")]
    internal static partial void ExpiredAssignmentsKept(this ILogger logger, string refusal);

    [LoggerMessage(EventId = 380, Level = LogLevel.Warning, Message = "A remoção das atribuições de concessões vencidas não rodou, falha {FailureType}; a próxima rodada tenta de novo")]
    internal static partial void ExpiredAssignmentsFailed(this ILogger logger, string failureType);

    [LoggerMessage(EventId = 367, Level = LogLevel.Warning, Message = "{Count} concessões perto do fim não têm a quem avisar: quem concedeu não está ativo e o domínio não tem Curadoria ativa")]
    internal static partial void EndingGrantsUnwarned(this ILogger logger, int count);
}
