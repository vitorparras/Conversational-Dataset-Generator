using Core.Persistence.Content;
using Core.Persistence.Content.Rerun;
using Core.Persistence.Content.Writing;

namespace Core.Host.Submissions;

/// <summary>What the answer of a rerun opens of the other items of the batch, each with its event: the map, the raw text and the occurrences of an item.</summary>
/// <param name="MapOf">The entries of a map, by its id; none when it did not open.</param>
/// <param name="Raw">The raw text of an item; none when it did not open.</param>
/// <param name="Occurrences">The occurrences of an item; none when they did not open or were never decided.</param>
internal sealed record BatchReading(
    Func<long, CancellationToken, Task<IReadOnlyList<NewMapEntry>?>> MapOf,
    Func<long, CancellationToken, Task<string?>> Raw,
    Func<long, CancellationToken, Task<IReadOnlyList<ItemOccurrence>?>> Occurrences)
{
    /// <summary>The reading the item was read with; none when its batch was not read.</summary>
    internal static BatchReading? Of(RerunSource held) => held.Reading is { } reading ? new(reading.MapAsync, reading.RawAsync, reading.OccurrencesAsync) : null;
}
