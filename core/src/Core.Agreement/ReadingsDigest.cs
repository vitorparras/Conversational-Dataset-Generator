using System.Security.Cryptography;
using System.Text.Json;

namespace Core.Agreement;

/// <summary>The digest of the readings a campaign was measured over: equal for the same readings in any order, and another as soon as one of them differs in what is measured.</summary>
public static class ReadingsDigest
{
    /// <summary>The SHA-256 of the readings, in lower case hexadecimal.</summary>
    public static string Of(IEnumerable<ItemReading> readings) =>
        Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            readings.Select(Canonical).OrderBy(reading => reading.Item).ThenBy(reading => reading.Person, StringComparer.Ordinal).ThenBy(reading => JsonSerializer.Serialize(reading), StringComparer.Ordinal))));

    private static ItemReading Canonical(ItemReading reading)
    {
        string[] categories = [.. reading.Categories.Order(StringComparer.Ordinal)];
        var dimensions = new SortedDictionary<string, string>(reading.Dimensions.ToDictionary(), StringComparer.Ordinal);

        // The item where a message first appears is marked as such only when another repeats it, and it counts the same before and after.
        var first = reading.FirstOccurrence ?? reading.Item;
        return reading with { Categories = categories, Dimensions = dimensions, FirstOccurrence = first };
    }
}
