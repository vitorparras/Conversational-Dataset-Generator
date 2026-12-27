using System.Diagnostics.CodeAnalysis;

namespace Core.Host;

/// <summary>What the host writes about the draw of the shifts of the dates: the domain and the type of a failure, never a shift nor a date of one.</summary>
[SuppressMessage("ApiDesign", "RS0030", Justification = "The generated bodies are the one sanctioned caller of ILogger.Log.")]
internal static partial class DateShiftDrawingLogMessages
{
    [LoggerMessage(
        EventId = 387,
        Level = LogLevel.Error,
        Message = "Deslocamento das datas: o do domínio {DomainId} está guardado e não abre, e nenhum outro foi sorteado; a exportação do domínio segue recusada")]
    internal static partial void DateShiftLost(this ILogger logger, int domainId);

    [LoggerMessage(
        EventId = 388,
        Level = LogLevel.Error,
        Message = "Deslocamento das datas: a partida não o garantiu no domínio {DomainId}, falha {FailureType}; a exportação do domínio segue recusada até uma partida que consiga")]
    internal static partial void DateShiftNotDrawn(this ILogger logger, int domainId, string failureType);

    [LoggerMessage(EventId = 389, Level = LogLevel.Error, Message = "Deslocamento das datas: a chave mestra não foi lida, e nenhum foi sorteado; a próxima partida tenta de novo")]
    internal static partial void DateShiftKeyUnread(this ILogger logger);

    [LoggerMessage(EventId = 390, Level = LogLevel.Error, Message = "Deslocamento das datas: os domínios não foram lidos, falha {FailureType}; a próxima partida tenta de novo")]
    internal static partial void DateShiftDomainsUnread(this ILogger logger, string failureType);
}
