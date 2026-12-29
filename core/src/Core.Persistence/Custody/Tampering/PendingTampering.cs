namespace Core.Persistence.Custody.Tampering;

/// <summary>The last tampering recorded that a domain has not decided on.</summary>
/// <param name="Sequence">Its event.</param>
/// <param name="Document">The document that concluded it, by its protocol.</param>
/// <param name="RecordedAt">When it was recorded.</param>
public sealed record PendingTampering(long Sequence, string Document, DateTimeOffset RecordedAt);
