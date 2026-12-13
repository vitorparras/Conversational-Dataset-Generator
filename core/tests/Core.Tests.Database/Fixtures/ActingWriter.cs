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
    public Task<PseudonymizedWrite> AddPseudonymizedItemAsync(int domainId, long batchId, NewItemText item, CancellationToken cancellationToken) =>
        Inner.AddPseudonymizedItemAsync(Actor, domainId, batchId, item, cancellationToken);

    /// <summary>Holds for the batch the markers given, all or none.</summary>
    public Task<IReadOnlyList<string>> ReserveMarkersAsync(int domainId, long batchId, IReadOnlyList<string> markers, CancellationToken cancellationToken) =>
        Inner.ReserveMarkersAsync(Actor, domainId, batchId, markers, cancellationToken);
}

/// <summary>The writer of a test for an actor, as the tests called it before the actor went into each call.</summary>
internal static class ActingWriters
{
    /// <summary>The writer, writing for the actor given.</summary>
    internal static ActingWriter As(this ContentWriter writer, ContentActor actor) => new(writer, actor);
}
