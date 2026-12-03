using Core.Persistence.Content.Writing;

namespace Core.Persistence.Tests.Fixtures;

/// <summary>The map of an item alone, which only the tests of the module write: the system writes it with its item.</summary>
internal static class SeededMaps
{
    /// <summary>Adds the map of the item to the batch of the domain and answers its identifier.</summary>
    public static Task<long> AddReversalMapAsync(this SeededWriter writer, int domainId, long itemId, string entries, CancellationToken cancellationToken) =>
        writer.Inner.AddReversalMapAsync(domainId, new NewReversalMap(domainId, itemId, entries), cancellationToken);
}
