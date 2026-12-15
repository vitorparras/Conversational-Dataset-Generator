namespace Core.Persistence.Content.Criteria;

/// <summary>A decision of criterion, opened, as it stood at the moment it was read for.</summary>
/// <param name="Id">Its identifier, which grows with each decision.</param>
/// <param name="DecidedAt">Since when it holds.</param>
/// <param name="Question">The question it answers.</param>
/// <param name="Decision">What was decided.</param>
/// <param name="Reason">Why it was decided.</param>
public sealed record CriterionDecision(long Id, DateTimeOffset DecidedAt, string Question, string Decision, string Reason)
{
    /// <summary>The decision this one took the place of.</summary>
    public CriterionReference? Replaces { get; init; }

    /// <summary>The decision that took the place of this one; none while it is in force.</summary>
    public CriterionReference? ReplacedBy { get; init; }
}
