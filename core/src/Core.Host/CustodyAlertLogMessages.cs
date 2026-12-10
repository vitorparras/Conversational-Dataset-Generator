using System.Diagnostics.CodeAnalysis;

namespace Core.Host;

/// <summary>What the host writes of a warning by e-mail: the condition and, on failure, the type of the failure; never the mailbox, the server answer nor the text of the failure.</summary>
[SuppressMessage("ApiDesign", "RS0030", Justification = "The generated bodies are the one sanctioned caller of ILogger.Log.")]
internal static partial class CustodyAlertLogMessages
{
    [LoggerMessage(EventId = 362, Level = LogLevel.Information, Message = "Aviso por e-mail enviado: {Alert}")]
    internal static partial void AlertSent(this ILogger logger, CustodyAlert alert);

    [LoggerMessage(
        EventId = 363,
        Level = LogLevel.Warning,
        Message = "Aviso por e-mail não enviado: {Alert}; o transporte Tls (porta 465) não é aceito pelo envio, que só sobe a conexão por StartTls")]
    internal static partial void AlertNotSentOverTls(this ILogger logger, CustodyAlert alert);

    [LoggerMessage(
        EventId = 364,
        Level = LogLevel.Error,
        Message = "Aviso por e-mail não enviado: {Alert}, falha {FailureType}; sai outro só quando a condição acabar e voltar")]
    internal static partial void AlertNotSent(this ILogger logger, CustodyAlert alert, string failureType);
}
