namespace Core.Persistence.Ingestion;

/// <summary>How a reading of the counts of a domain ended.</summary>
public enum ProgressOutcome
{
    /// <summary>The counts were read and the chain recorded the reading.</summary>
    Read,

    /// <summary>The person holds no grant in force in the domain: nothing was read nor recorded.</summary>
    WithoutGrant,

    /// <summary>The chain did not record the reading, so no count is given.</summary>
    NotRecorded,
}
