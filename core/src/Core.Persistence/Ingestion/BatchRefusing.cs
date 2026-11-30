namespace Core.Persistence.Ingestion;

/// <summary>The review of the sample that stops at an item without the pseudonymized text: the whole batch is rejected with it, and nothing of personal data is told found.</summary>
/// <param name="DomainId">The domain of the batch.</param>
/// <param name="BatchId">The batch whose sample was drawn.</param>
/// <param name="ReviewerId">The person who reviewed the sample.</param>
/// <param name="Place">The place of the item, the first of the sample without the pseudonymized text, counted from 1 in the order of the sample.</param>
public sealed record BatchRefusing(int DomainId, long BatchId, long ReviewerId, int Place);
