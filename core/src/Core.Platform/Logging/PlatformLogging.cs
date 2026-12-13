using Microsoft.Extensions.Compliance.Redaction;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;

namespace Core.Platform.Logging;

/// <summary>How the platform logs: one line per event on the console, and every classified value erased before any destination sees it.</summary>
public static class PlatformLogging
{
    /// <summary>The category of the web host that writes the start and the end of each request, with the address and its query.</summary>
    public const string RequestLines = "Microsoft.AspNetCore.Hosting.Diagnostics";

    /// <summary>Replaces whatever providers the host added with the line console, and turns redaction on in the logging pipeline.
    /// The line console needs a <see cref="TimeProvider"/> registered. The line of each request is left out, because it carries the query of the address, which may carry a code.</summary>
    public static void Configure(ILoggingBuilder logging)
    {
        ArgumentNullException.ThrowIfNull(logging);
        _ = logging.ClearProviders()
            .AddConsole(console => console.FormatterName = LineConsoleFormatter.FormatterName)
            .AddConsoleFormatter<LineConsoleFormatter, ConsoleFormatterOptions>()
            .AddFilter(RequestLines, LogLevel.Warning)
            .EnableRedaction();
    }

    /// <summary>Erases material, identity and secret alike; no classification of the platform keeps its value.</summary>
    public static void EraseSensitiveData(IRedactionBuilder redaction)
    {
        ArgumentNullException.ThrowIfNull(redaction);
        _ = redaction.SetRedactor<ErasingRedactor>(
            DataClassifications.Material, DataClassifications.Identity, DataClassifications.Secret);
    }
}
