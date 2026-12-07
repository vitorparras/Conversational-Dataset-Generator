using System.Text.Json;
using System.Text.Json.Serialization;
using Core.Platform.Text;

namespace Core.Persistence.Content;

/// <summary>How the occurrences of an item are written before they are sealed and read after they are opened: the one place their form is declared.</summary>
internal static class OccurrenceJson
{
    private static readonly JsonSerializerOptions Options = Create();

    /// <summary>The options of the sealed occurrences, built at each call; <see cref="Options"/> keeps one for every item.</summary>
    internal static JsonSerializerOptions Create() => new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        AllowDuplicateProperties = false,
    };

    internal static string Write(IEnumerable<ItemOccurrence> occurrences)
    {
        var rows = occurrences.Select(Written).ToList();
        return JsonSerializer.Serialize(rows, Options);
    }

    /// <exception cref="InvalidDataException">What was sealed is not a list of occurrences; the seal authenticates it, so this is a defect and not a case.</exception>
    internal static List<ItemOccurrence> Read(string json)
    {
        var rows = JsonSerializer.Deserialize<List<Row>>(json, Options) ?? throw new InvalidDataException("The sealed occurrences are not a list.");
        var occurrences = rows.Select(Occurrence).ToList();
        return occurrences;
    }

    private static Row Written(ItemOccurrence occurrence) => new(occurrence.Start, occurrence.End, occurrence.Kind, occurrence.Destination.ToString(), OffsetUnit.CodePoint);

    private static ItemOccurrence Occurrence(Row row)
    {
        if (row.Unit is not null && !string.Equals(row.Unit, OffsetUnit.CodePoint, StringComparison.Ordinal))
        {
            throw new InvalidDataException("The sealed occurrences count their limits in another unit.");
        }

        return Enum.TryParse<OccurrenceDestination>(row.Destination, ignoreCase: false, out var destination)
            ? new ItemOccurrence(row.Start, row.End, row.Kind, destination)
            : throw new InvalidDataException("The sealed occurrences name a destination that is not one of the three.");
    }

    /// <summary>An occurrence as sealed; one sealed before the unit was written counted in code points, the only unit the core ever stored.</summary>
    private sealed record Row(int Start, int End, string Kind, string Destination, string? Unit = null);
}
