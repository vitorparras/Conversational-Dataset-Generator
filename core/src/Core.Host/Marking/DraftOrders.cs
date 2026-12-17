namespace Core.Host.Marking;

/// <summary>The sendings of the drafts the person has of one item, shared by every form of it: each level has its own order, and a page numbers the ones of both together.</summary>
internal sealed class DraftOrders
{
    /// <summary>The sendings that arrived, which a page loaded again waits for out of the turn.</summary>
    internal DraftArrivals Arrivals { get; } = new();

    internal DraftOrder OfItem { get; } = new();

    internal DraftOrder OfMaterial { get; } = new();

    /// <summary>The page was loaded again without the sending of the place given, whose level nobody knows yet.</summary>
    internal void Await(DraftOrder.Place place, DraftOrder.Recordings now)
    {
        OfItem.Await(place, now);
        OfMaterial.Await(place, now);
    }
}
