using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Core.Agreement.Tests;

/// <summary>The cases of core/tests/fixtures/agreement, each with the answers worked out by hand and why.</summary>
internal static class KnownAnswers
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private static readonly Lazy<IReadOnlyList<KnownCase>> Known = new(Read);

    public static IEnumerable<string> Names => Known.Value.Select(known => known.Name);

    public static KnownCase Of(string name) => Known.Value.Single(known => known.Name == name);

    /// <summary>The exact fraction a text such as 2/3 or 4 stands for.</summary>
    public static Fraction? Exact(string? text)
    {
        if (text is null)
        {
            return null;
        }

        var parts = text.Split('/').Select(part => BigInteger.Parse(part, System.Globalization.CultureInfo.InvariantCulture)).ToList();
        return Fraction.Of(parts[0], parts.Count == 1 ? BigInteger.One : parts[1]);
    }

    private static IReadOnlyList<KnownCase> Read()
    {
        var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "agreement", "known-answers.json"));
        return JsonSerializer.Deserialize<KnownFile>(text, Json)?.Cases ?? throw new InvalidOperationException("The set of known answers is empty.");
    }

    private sealed record KnownFile(IReadOnlyList<KnownCase> Cases);
}
