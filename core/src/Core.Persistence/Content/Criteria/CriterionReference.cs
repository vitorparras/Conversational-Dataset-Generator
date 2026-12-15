namespace Core.Persistence.Content.Criteria;

/// <summary>A decision of criterion named by another.</summary>
/// <param name="Id">Its identifier.</param>
/// <param name="DecidedAt">Since when it holds.</param>
public sealed record CriterionReference(long Id, DateTimeOffset DecidedAt);
