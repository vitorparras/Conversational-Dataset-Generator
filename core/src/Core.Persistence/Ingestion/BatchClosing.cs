using Core.Persistence.Content;
using Core.Persistence.Custody;

namespace Core.Persistence.Ingestion;

/// <summary>Which batch closes, in which domain, and who closes it.</summary>
/// <param name="DomainId">The domain of the batch.</param>
/// <param name="BatchId">The batch to close.</param>
/// <param name="Author">A person, who must be active, or the system.</param>
public sealed record BatchClosing(int DomainId, long BatchId, CustodyAuthor Author)
{
    /// <summary>The person whose submission the system closes the batch for, who the transaction acts for; null when a person closes it.</summary>
    public long? Submitter { get; init; }

    /// <summary>Who the transaction acts for when it is not the person who closes or submitted, as the synthetic sample of the recovery does; null when it is that person.</summary>
    public ContentActor? ActingFor { get; init; }

    /// <summary>Who the transaction acts for: the one named for it or, failing that, the person who closes the batch or, when the system closes it, the person whose submission it is.</summary>
    internal ContentActor Actor =>
        ActingFor ?? ContentActor.Person(Author.PersonId ?? Submitter ?? throw new InvalidOperationException("A closing by the system names the person whose submission it is."));
}
