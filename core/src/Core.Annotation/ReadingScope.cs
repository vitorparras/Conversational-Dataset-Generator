namespace Core.Annotation;

/// <summary>
/// The scope an annotation was made in (requirement 025): the block of the material its item is in, by the first and the last item of it and never by the number of the block, so that
/// another size of block leaves it as it was; or the whole material. The core derives it from the items whose text it opened for the person, and nobody declares it.
/// </summary>
/// <param name="First">The first item of the block, in the order of the material; none when the scope is the whole material.</param>
/// <param name="Last">The last item of the block, in the order of the material; none when the scope is the whole material.</param>
/// <param name="NeighbourRead">Whether the person read any item of the material outside the block; none when the scope is the whole material, which has no neighbour.</param>
/// <param name="ItemsRead">How many items of the material the person read, zero when they opened none.</param>
public sealed record ReadingScope(long? First, long? Last, bool? NeighbourRead, int ItemsRead)
{
    /// <summary>The scope of an annotation of an item: its block, also when the person opened none, and then nothing was read.</summary>
    /// <param name="material">Every item of the material, in its order, whatever order or filter the person read it in.</param>
    /// <param name="item">The item annotated, one of the material.</param>
    /// <param name="read">The items the person read.</param>
    /// <param name="blockSize">How many items a block holds.</param>
    public static ReadingScope OfBlock(IReadOnlyList<long> material, long item, IReadOnlyCollection<long> read, int blockSize)
    {
        ArgumentNullException.ThrowIfNull(material);
        ArgumentNullException.ThrowIfNull(read);
        ArgumentOutOfRangeException.ThrowIfLessThan(blockSize, 1);
        var block = material.Chunk(blockSize).FirstOrDefault(items => items.Contains(item))
            ?? throw new ArgumentException("The item is not of the material.", nameof(item));
        return new ReadingScope(block[0], block[^1], read.Except(block).Any(), read.Count);
    }

    /// <summary>The scope of an annotation of the whole material.</summary>
    /// <param name="read">The items the person read.</param>
    public static ReadingScope OfWhole(IReadOnlyCollection<long> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        return new ReadingScope(null, null, null, read.Count);
    }
}
