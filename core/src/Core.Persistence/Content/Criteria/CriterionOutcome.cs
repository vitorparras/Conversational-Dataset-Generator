namespace Core.Persistence.Content.Criteria;

/// <summary>What became of a decision of criterion sent to be recorded.</summary>
public enum CriterionOutcome
{
    /// <summary>The decision was recorded and is in force.</summary>
    Recorded,

    /// <summary>The person has the same decision in force already, and nothing was written.</summary>
    AlreadyRecorded,

    /// <summary>The question, the decision or the reason is missing, and nothing was written.</summary>
    Incomplete,

    /// <summary>The person does not curate the domain, and nothing was written.</summary>
    NotCuration,

    /// <summary>The decision to be replaced is not in force in the domain, and nothing was written.</summary>
    NotInForce,
}
