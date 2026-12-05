using System.Diagnostics.CodeAnalysis;

namespace Core.Host.Operators;

/// <summary>What the host writes about the code of the first person: where it is and what failed, never the code (requirement 021).</summary>
[SuppressMessage("ApiDesign", "RS0030", Justification = "The generated bodies are the one sanctioned caller of ILogger.Log.")]
internal static partial class FirstOperatorLogMessages
{
    [LoggerMessage(EventId = 357, Level = LogLevel.Information, Message = "Cadastro vazio: o código da primeira pessoa está no arquivo primeira-pessoa.codigo, na pasta do núcleo")]
    internal static partial void FirstOperatorCodeWritten(this ILogger logger);

    [LoggerMessage(
        EventId = 358,
        Level = LogLevel.Error,
        Message = "O código da primeira pessoa não foi gravado em arquivo: {FailureType}; confira o banco e a permissão da pasta do núcleo e reinicie")]
    internal static partial void FirstOperatorCodeNotWritten(this ILogger logger, string failureType);

    [LoggerMessage(
        EventId = 359,
        Level = LogLevel.Warning,
        Message = "O arquivo primeira-pessoa.codigo não foi apagado: {FailureType}; o código dele já não vale, e o arquivo pode ser apagado à mão")]
    internal static partial void FirstOperatorCodeNotDeleted(this ILogger logger, string failureType);
}
