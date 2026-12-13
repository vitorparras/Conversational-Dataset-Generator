namespace Core.Persistence.Content;

/// <summary>The batch the occurrences and the marks are written for, with the domain it belongs to and who writes them.</summary>
/// <param name="Actor">Who the writing acts for.</param>
/// <param name="DomainId">The domain of the batch.</param>
/// <param name="BatchId">The batch, which must be open.</param>
public sealed record ReplicationTarget(ContentActor Actor, int DomainId, long BatchId);
