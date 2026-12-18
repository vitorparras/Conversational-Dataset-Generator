namespace Core.Persistence.Content.Criteria;

/// <summary>What the curation typed of a decision of criterion.</summary>
/// <param name="Question">The question the decision answers.</param>
/// <param name="Decision">What was decided.</param>
/// <param name="Reason">Why it was decided.</param>
/// <param name="Replaces">The decision in force this one takes the place of; none for a new question.</param>
public sealed record CriterionDraft(string? Question, string? Decision, string? Reason, long? Replaces = null)
{
    /// <summary>Whether who wrote it was shown what looks like personal data in it and said it is not, which the recording keeps as an event without the text.</summary>
    public bool Confirmed { get; init; }

    /// <summary>Whether the question, the decision and the reason were all given.</summary>
    public bool IsComplete => !string.IsNullOrWhiteSpace(Question) && !string.IsNullOrWhiteSpace(Decision) && !string.IsNullOrWhiteSpace(Reason);
}
