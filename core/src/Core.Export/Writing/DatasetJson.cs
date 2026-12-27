using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Unicode;

namespace Core.Export.Writing;

/// <summary>How every file writes its JSON: the keys in the order they are given, no space, and the letters as they are.</summary>
internal static class DatasetJson
{
    private static readonly JsonSerializerOptions Compact = new() { Encoder = JavaScriptEncoder.Create(UnicodeRanges.All) };

    internal static string Of(JsonNode node) => node.ToJsonString(Compact);

    internal static DatasetFile File(string name, JsonNode node) => Lines(name, [Of(node)]);

    internal static DatasetFile Lines(string name, IEnumerable<string> lines) =>
        new(name, Encoding.UTF8.GetBytes(string.Concat(lines.Select(line => line + "\n"))));

    internal static JsonArray List(IEnumerable<JsonNode?> values) => new([.. values]);

    internal static JsonArray Sorted(IEnumerable<string> values) =>
        List(values.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(value => (JsonNode?)value));

    internal static string? Moment(DateTimeOffset? moment, int days) =>
        moment?.UtcDateTime.AddDays(days).ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", CultureInfo.InvariantCulture);
}
