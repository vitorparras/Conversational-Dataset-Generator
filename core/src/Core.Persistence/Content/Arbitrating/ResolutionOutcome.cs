namespace Core.Persistence.Content.Arbitrating;

/// <summary>What became of the resolution of a divergence; all but the first wrote nothing.</summary>
public enum ResolutionOutcome
{
    /// <summary>It was written, with its event.</summary>
    Resolved,

    /// <summary>The domain holds no such divergence, between such readings, of an item that still has its text.</summary>
    NotFound,

    /// <summary>The person does not arbitrate in the domain.</summary>
    NotArbitrator,

    /// <summary>The person wrote one of the two readings.</summary>
    AuthorOfAReading,

    /// <summary>Somebody resolved it first.</summary>
    AlreadyResolved,

    /// <summary>The motive is not one of what was decided, or the reason is not one of the version of the campaign.</summary>
    MotiveNotListed,

    /// <summary>The chain did not take the event.</summary>
    NotRecorded,
}
