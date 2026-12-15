using System.Collections.Concurrent;

namespace Core.Host.Marking;

/// <summary>The items whose text the core opened for the person under one load of the form, which only the server adds to, and which the scope of the annotation comes from.</summary>
internal sealed class ReadItems
{
    private readonly ConcurrentDictionary<long, bool> items = new();

    /// <summary>The items read so far, each once.</summary>
    internal IReadOnlyCollection<long> Snapshot() => [.. items.Keys];

    internal void Add(IEnumerable<long> read)
    {
        foreach (var item in read)
        {
            items[item] = true;
        }
    }
}
