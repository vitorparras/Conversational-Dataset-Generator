using System.Diagnostics.CodeAnalysis;
using Core.Persistence.Content.Glossary;

namespace Core.Host;

/// <summary>What the host writes about the check of the glossary: the domain, the entry, the state and the type of a failure, never a word of the entry nor of the material.</summary>
[SuppressMessage("ApiDesign", "RS0030", Justification = "The generated bodies are the one sanctioned caller of ILogger.Log.")]
internal static partial class GlossaryCheckLogMessages
{
    [LoggerMessage(EventId = 383, Level = LogLevel.Information, Message = "Conferência do glossário: verbete {EntryId} do domínio {DomainId}, {State}")]
    internal static partial void GlossaryChecked(this ILogger logger, long entryId, int domainId, GlossaryEntryState state);

    [LoggerMessage(
        EventId = 384,
        Level = LogLevel.Error,
        Message = "Conferência do glossário: há verbete esperando no domínio {DomainId} e a chave mestra não foi lida; nova tentativa no ciclo seguinte")]
    internal static partial void GlossaryKeyUnread(this ILogger logger, int domainId);

    [LoggerMessage(
        EventId = 385,
        Level = LogLevel.Error,
        Message = "Conferência do glossário interrompida no domínio {DomainId}: {FailureType}; o verbete segue em conferência, e o ciclo seguinte continua de onde parou")]
    internal static partial void GlossaryInterrupted(this ILogger logger, int domainId, string failureType);

    [LoggerMessage(EventId = 386, Level = LogLevel.Error, Message = "Conferência do glossário: os domínios não foram lidos, falha {FailureType}; nova tentativa no ciclo seguinte")]
    internal static partial void GlossaryDomainsUnread(this ILogger logger, string failureType);
}
