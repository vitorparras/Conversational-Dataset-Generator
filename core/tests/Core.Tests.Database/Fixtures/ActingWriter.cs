using Core.Persistence.Content;
using Core.Persistence.Content.Writing;

namespace Core.Persistence.Tests.Fixtures;

/// <summary>The writer of a test, which writes always for the same actor: the real writer receives it at each call.</summary>
internal sealed class ActingWriter
{
    /// <summary>The real writer and the actor its writings act for.</summary>
    internal ActingWriter(ContentWriter inner, ContentActor actor)
    {
        Inner = inner;
        Actor = actor;
    }

    /// <summary>The real writer, for what only the tests of the module may call.</summary>
    internal ContentWriter Inner { get; }

    /// <summary>Who the writings act for.</summary>
    internal ContentActor Actor { get; }

    /// <summary>Adds the item to the batch of the domain and answers its identifier.</summary>
    public Task<long> AddItemTextAsync(int domainId, long batchId, NewItemText item, CancellationToken cancellationToken) =>
        Inner.AddItemTextAsync(Actor, domainId, batchId, item, cancellationToken);

    /// <summary>Adds the pseudonymized item to the batch of the domain with its map and its markers, in one transaction.</summary>
    public async Task<PseudonymizedItemWrite> AddPseudonymizedItemAsync(int domainId, long batchId, NewItemText item, CancellationToken cancellationToken)
    {
        var written = await AddPseudonymizedItemsAsync(domainId, new(batchId, [item]), cancellationToken);
        return new(written.Taken.Count == 0 ? written.ItemIds[0] : null, written.Taken);
    }

    /// <summary>Adds the group of pseudonymized items of the domain, in one transaction.</summary>
    public Task<PseudonymizedWrite> AddPseudonymizedItemsAsync(int domainId, NewItemGroup group, CancellationToken cancellationToken) =>
        Inner.AddPseudonymizedItemsAsync(Actor, domainId, group, cancellationToken);

    /// <summary>Holds for the batch the markers given, all or none.</summary>
    public Task<IReadOnlyList<string>> ReserveMarkersAsync(int domainId, long batchId, IReadOnlyList<string> markers, CancellationToken cancellationToken) =>
        Inner.ReserveMarkersAsync(Actor, domainId, batchId, markers, cancellationToken);
}

/// <summary>What became of a group of one item: its identifier, or none and the markers another batch held.</summary>
internal sealed record PseudonymizedItemWrite(long? ItemId, IReadOnlyList<string> Taken);

/// <summary>The writer of a test for an actor, as the tests called it before the actor went into each call.</summary>
internal static class ActingWriters
{
    /// <summary>The writer, writing for the actor given.</summary>
    internal static ActingWriter As(this ContentWriter writer, ContentActor actor) => new(writer, actor);
}
