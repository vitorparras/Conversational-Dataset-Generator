namespace Core.Persistence.Content.Measuring;

/// <summary>What became of the reading of the measurements of a campaign; nothing is recorded but when it was read.</summary>
public enum SeriesOutcome
{
    /// <summary>It was read, with its event.</summary>
    Read,

    /// <summary>The person does not evaluate the domain by a grant in force.</summary>
    NotEvaluation,

    /// <summary>The domain has no such campaign.</summary>
    NotFound,

    /// <summary>The chain did not take the event, so nothing is handed over.</summary>
    NotRecorded,
}
