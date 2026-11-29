using System.Globalization;
using System.Text;

namespace Core.Platform.Logging;

/// <summary>The fields of one log line, and what the line may show of each: the text of a field the platform does not declare is erased from the tags and from the message.</summary>
/// <remarks>The constructor is not a primary one, which the C# parser of the pinned semgrep cannot read.</remarks>
internal sealed class LogLineFields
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

    /// <summary>
    /// The message rebuilt from its template, each placeholder filled with what the line may show of its field: a placeholder is a key between braces, with no brace inside, that does
    /// not start with a comma or a colon, and may carry an alignment or a format after one.
    /// </summary>
    internal string Erased()
    {
        var template = pairs.FirstOrDefault(pair => pair.Key == OriginalFormatKey).Value as string ?? string.Empty;
        var erased = new StringBuilder(template.Length);
        var at = 0;
        while (at < template.Length)
        {
            if (PlaceholderEnd(template, at) is var end and > 0)
            {
                var placeholder = template.AsSpan(at + 1, end - at - 1);
                var key = placeholder.IndexOfAny(',', ':') is var cut and >= 0 ? placeholder[..cut] : placeholder;
                _ = erased.Append(Value(Field(key.ToString())));
                at = end + 1;
            }
            else
            {
                _ = erased.Append(template[at]);
                at++;
            }
        }

        return erased.ToString();
    }

    /// <summary>Each field but the template, as <c> key=value</c>, with the value erased when the line may not show it.</summary>
    internal string Tags() => string.Concat(pairs.Where(pair => pair.Key != OriginalFormatKey).Select(pair => " " + pair.Key + "=" + Value(pair)));

    private static string Value(KeyValuePair<string, object?> pair) =>
        pair.Key is not null && LogFields.Shows(pair.Key, pair.Value) ? Convert.ToString(pair.Value, CultureInfo.InvariantCulture) ?? string.Empty : string.Empty;

    /// <summary>Where the placeholder that opens at the position given closes; none when no placeholder opens there.</summary>
    private static int PlaceholderEnd(string template, int at)
    {
        if (template[at] != '{' || at + 1 >= template.Length || template[at + 1] is ',' or ':')
        {
            return -1;
        }

        var end = template.IndexOfAny(['{', '}'], at + 1);
        return end > at + 1 && template[end] == '}' ? end : -1;
    }

    private KeyValuePair<string, object?> Field(string key) => pairs.FirstOrDefault(pair => string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase));
}
