using System.Globalization;
using System.Text.RegularExpressions;

namespace Core.Platform.Logging;

/// <summary>The fields of one log line, and what the line may show of each: the text of a field the platform does not declare is erased from the tags and from the message.</summary>
/// <remarks>The constructor is not a primary one, which the C# parser of the pinned semgrep cannot read.</remarks>
internal sealed partial class LogLineFields
{
    private const string OriginalFormatKey = "{OriginalFormat}";

    private readonly IReadOnlyList<KeyValuePair<string, object?>> pairs;

    /// <summary>Initializes a new instance of the <see cref="LogLineFields" /> class.</summary>
    /// <param name="pairs">The fields the line was logged with, the template among them.</param>
    internal LogLineFields(IReadOnlyList<KeyValuePair<string, object?>> pairs)
    {
        this.pairs = pairs;
    }

    /// <summary>Whether every field may be shown as it is, so that the message can be written as it was formatted.</summary>
    internal bool AllShown => pairs.All(pair => pair.Key == OriginalFormatKey || LogFields.Shows(pair.Key, pair.Value));

    /// <summary>The message rebuilt from its template, each placeholder filled with what the line may show of its field.</summary>
    internal string Erased() =>
        Placeholder().Replace(
            pairs.FirstOrDefault(pair => pair.Key == OriginalFormatKey).Value as string ?? string.Empty,
            match => Value(pairs.FirstOrDefault(pair => string.Equals(pair.Key, match.Groups["key"].Value, StringComparison.OrdinalIgnoreCase))));

    /// <summary>Each field but the template, as <c> key=value</c>, with the value erased when the line may not show it.</summary>
    internal string Tags() => string.Concat(pairs.Where(pair => pair.Key != OriginalFormatKey).Select(pair => " " + pair.Key + "=" + Value(pair)));

    private static string Value(KeyValuePair<string, object?> pair) =>
        pair.Key is not null && LogFields.Shows(pair.Key, pair.Value) ? Convert.ToString(pair.Value, CultureInfo.InvariantCulture) ?? string.Empty : string.Empty;

    [GeneratedRegex(@"\{(?<key>[^{}:,]+)(?:[,:][^{}]*)?\}", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Placeholder();
}
