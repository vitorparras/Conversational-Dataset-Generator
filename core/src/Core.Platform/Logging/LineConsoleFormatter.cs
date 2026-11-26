using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Console;

namespace Core.Platform.Logging;

/// <summary>Writes each event as one plain line: timestamp, level, category, event, message, tags, then the exception's type and frames.
/// Text that no declared field holds is erased from the message and from the tags.</summary>
public sealed partial class LineConsoleFormatter : ConsoleFormatter
{
    /// <summary>The name the console provider knows this formatter by.</summary>
    public static string FormatterName { get; } = "line";

    private const string TimestampFormat = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";
    private const string OriginalFormatKey = "{OriginalFormat}";
    private const string LineBreakReplacement = " | ";
    private const string InnerExceptionSeparator = " <- ";

    private readonly TimeProvider clock;

    /// <summary>A formatter that stamps each line with the time its clock gives.</summary>
    public LineConsoleFormatter(TimeProvider clock)
        : base(FormatterName)
    {
        this.clock = clock;
    }

    /// <inheritdoc />
    public override void Write<TState>(in LogEntry<TState> logEntry, IExternalScopeProvider? scopeProvider, TextWriter textWriter)
    {
        ArgumentNullException.ThrowIfNull(textWriter);
        var tags = logEntry.State as IReadOnlyList<KeyValuePair<string, object?>>;
        var line = Head(logEntry, tags) + Tags(tags) + Describe(logEntry.Exception);
        textWriter.WriteLine(OneLine(line));
    }

    private string Head<TState>(in LogEntry<TState> entry, IReadOnlyList<KeyValuePair<string, object?>>? tags)
    {
        var timestamp = clock.GetUtcNow().ToString(TimestampFormat, CultureInfo.InvariantCulture);
        var message = tags is null || tags.All(Shown) ? entry.Formatter(entry.State, entry.Exception) : Erased(tags);
        return string.Create(
            CultureInfo.InvariantCulture, $"{timestamp} {Label(entry.LogLevel)} {entry.Category}[{entry.EventId.Id}] {message}");
    }

    /// <summary>The message rebuilt from its template, each placeholder filled with what the line may show of its field.</summary>
    private static string Erased(IReadOnlyList<KeyValuePair<string, object?>> tags) =>
        Placeholder().Replace(
            tags.FirstOrDefault(tag => tag.Key == OriginalFormatKey).Value as string ?? string.Empty,
            match => Value(tags.FirstOrDefault(tag => string.Equals(tag.Key, match.Groups["key"].Value, StringComparison.OrdinalIgnoreCase))));

    private static string Tags(IReadOnlyList<KeyValuePair<string, object?>>? tags) =>
        tags is null ? string.Empty : string.Concat(tags.Where(tag => tag.Key != OriginalFormatKey).Select(Tag));

    private static string Tag(KeyValuePair<string, object?> pair) => " " + pair.Key + "=" + Value(pair);

    private static bool Shown(KeyValuePair<string, object?> pair) => pair.Key == OriginalFormatKey || LogFields.Shows(pair.Key, pair.Value);

    private static string Value(KeyValuePair<string, object?> pair) =>
        pair.Key is not null && LogFields.Shows(pair.Key, pair.Value) ? Convert.ToString(pair.Value, CultureInfo.InvariantCulture) ?? string.Empty : string.Empty;

    [GeneratedRegex(@"\{(?<key>[^{}:,]+)(?:[,:][^{}]*)?\}", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Placeholder();

    /// <summary>The exception chain by type and frames only; its messages are text the platform never classified.</summary>
    private static string Describe(Exception? exception) =>
        exception is null
            ? string.Empty
            : " exception=" + string.Join(InnerExceptionSeparator, Chain(exception).Select(TypeAndFrames));

    private static string TypeAndFrames(Exception exception) =>
        exception.StackTrace is { } frames ? $"{exception.GetType().FullName} {frames}" : exception.GetType().FullName!;

    private static IEnumerable<Exception> Chain(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            yield return current;
        }
    }

    private static string OneLine(string text) =>
        string.Join(LineBreakReplacement, text.ReplaceLineEndings(Environment.NewLine).Split(Environment.NewLine).Select(part => part.Trim()));

    private static string Label(LogLevel level) => level switch
    {
        LogLevel.Trace => "TRACE",
        LogLevel.Debug => "DEBUG",
        LogLevel.Information => "INFO ",
        LogLevel.Warning => "WARN ",
        LogLevel.Error => "ERROR",
        LogLevel.Critical => "FATAL",
        LogLevel.None => "NONE ",
        _ => level.ToString(),
    };
}
