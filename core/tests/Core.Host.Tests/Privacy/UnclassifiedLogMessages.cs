using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;

namespace Core.Host.Tests.Privacy;

/// <summary>Messages a careless module might write: text no one classified, as a property and quoted by the template.</summary>
[SuppressMessage("ApiDesign", "RS0030", Justification = "The generated bodies are the one sanctioned caller of ILogger.Log.")]
internal static partial class UnclassifiedLogMessages
{
    [LoggerMessage(EventId = 101, Level = LogLevel.Information, Message = "Item sem classificação")]
    public static partial void TextSeen(this ILogger logger, [LogProperties(OmitReferenceName = true)] UnclassifiedItem item);

    [LoggerMessage(EventId = 102, Level = LogLevel.Information, Message = "Texto sem classificação: {Text}")]
    public static partial void TextQuoted(this ILogger logger, string text);
}
