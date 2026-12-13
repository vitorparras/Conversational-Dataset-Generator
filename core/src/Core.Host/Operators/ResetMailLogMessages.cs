using System.Diagnostics.CodeAnalysis;

namespace Core.Host.Operators;

/// <summary>What the host writes of the message of a reset: that it failed and the type of the failure; never the address, the link nor the text of the failure.</summary>
[SuppressMessage("ApiDesign", "RS0030", Justification = "The generated bodies are the one sanctioned caller of ILogger.Log.")]
internal static partial class ResetMailLogMessages
{
    [LoggerMessage(
        EventId = 365,
        Level = LogLevel.Warning,
        Message = "O link de reposição de senha não foi enviado por e-mail, falha {FailureType}; a tela da reposição o mostrou para a entrega em mão")]
    internal static partial void ResetLinkNotSent(this ILogger logger, string failureType);
}
