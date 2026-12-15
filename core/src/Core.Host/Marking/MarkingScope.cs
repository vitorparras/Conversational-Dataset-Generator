using Core.Annotation;
using Core.Host.Endpoints;
using Core.Persistence.Content;

namespace Core.Host.Marking;

/// <summary>The scope an annotation is recorded with, derived from what the core opened under the load of its form and never from the request.</summary>
internal static class MarkingScope
{
    /// <summary>The scope of the target served; none when its item is no longer of the person.</summary>
    internal static async Task<AnnotationScope?> OfAsync(ReadingDesk desk, ServedForm served, CancellationToken cancellationToken)
    {
        if (served.Item is not { } item)
        {
            return Stored(ReadingScope.OfWhole(served.Read.Snapshot()));
        }

        var outline = await desk.OutlineAsync(served.Reader, served.Domain, item, cancellationToken).ConfigureAwait(false);
        return outline is null ? null : Stored(OfBlock([.. outline.Parts.Select(part => part.ItemId)], item, served.Read));
    }

    /// <summary>The scope of an annotation of the item, among the items of its material in their order.</summary>
    internal static ReadingScope OfBlock(IReadOnlyList<long> material, long item, ReadItems read) => ReadingScope.OfBlock(material, item, read.Snapshot(), MaterialBlocks.Size);

    private static AnnotationScope Stored(ReadingScope scope) => new(scope.First, scope.Last, scope.NeighbourRead, scope.ItemsRead);
}
