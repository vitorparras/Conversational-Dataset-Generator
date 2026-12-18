namespace Core.Agreement;

/// <summary>Two readings of the same item.</summary>
internal sealed record ReadingPair(ItemReading First, ItemReading Second)
{
    /// <summary>Whether both principals were chosen, or both derived from a tie.</summary>
    public bool SameOrigin => First.PrincipalDerived == Second.PrincipalDerived;

    public static IEnumerable<ReadingPair> Of(IReadOnlyList<ItemReading> item) =>
        item.SelectMany((first, index) => item.Skip(index + 1).Select(second => new ReadingPair(first, second)));
}
