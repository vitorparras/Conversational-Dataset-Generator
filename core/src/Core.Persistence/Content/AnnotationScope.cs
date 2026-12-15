namespace Core.Persistence.Content;

/// <summary>
/// The scope an annotation was made in, as the core derived it: for an item or a span of it, the block by its first and its last item, and whether any item outside it was read; for a
/// material as a whole, none of the three. The number of the block is never stored, since another size of block would give it to other items.
/// </summary>
/// <param name="FirstItem">The first item of the block; none when the target is the whole material.</param>
/// <param name="LastItem">The last item of the block; none when the target is the whole material.</param>
/// <param name="NeighbourRead">Whether any item outside the block was read; none when the target is the whole material.</param>
/// <param name="ItemsRead">How many items of the material the person read.</param>
public sealed record AnnotationScope(long? FirstItem, long? LastItem, bool? NeighbourRead, int ItemsRead);
