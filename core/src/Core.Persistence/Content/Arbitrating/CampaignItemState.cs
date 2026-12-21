namespace Core.Persistence.Content.Arbitrating;

/// <summary>Where an item of a campaign stands; only the last four are of an item read by everyone it is assigned to, or already in divergence.</summary>
public enum CampaignItemState
{
    /// <summary>It still lacks a reading.</summary>
    AwaitingReading,

    /// <summary>Its readings do not diverge in what the campaign declared.</summary>
    NoDivergence,

    /// <summary>Its two readings diverge and nobody resolved it: it is not closed.</summary>
    InDivergence,

    /// <summary>Who arbitrates chose one of the two readings.</summary>
    Resolved,

    /// <summary>None of who read it decided, or who arbitrates said it cannot be decided.</summary>
    Undecidable,
}
