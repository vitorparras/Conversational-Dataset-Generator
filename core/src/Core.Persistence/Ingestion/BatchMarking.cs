namespace Core.Persistence.Ingestion;

/// <summary>The mark of a place of the sample as reviewed: the place right after the last one marked, counted from 1 in the order of the sample.</summary>
/// <param name="DomainId">The domain of the batch.</param>
/// <param name="BatchId">The batch.</param>
/// <param name="ReviewerId">The person who marks it.</param>
/// <param name="Place">The place.</param>
public sealed record BatchMarking(int DomainId, long BatchId, long ReviewerId, int Place);
