namespace Core.Persistence.Content.Exporting;

/// <summary>What became of sending an export to be produced.</summary>
public enum ExportRunAskOutcome
{
    /// <summary>It is to be produced, by this production or by the one of the same request that was still open.</summary>
    Asked,

    /// <summary>The domain holds no such request of this person, or the person does not curate the domain any more, and nothing was written.</summary>
    NotOfThisPerson,

    /// <summary>The request has no approval that holds, and nothing was written.</summary>
    NotApproved,

    /// <summary>The last verification of the chain failed, and nothing was written.</summary>
    ChainBroken,
}
