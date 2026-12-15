namespace Core.Persistence.Content.Drafting;

/// <summary>What became of a draft sent to be kept.</summary>
public enum DraftOutcome
{
    /// <summary>Kept, in the place of the one before.</summary>
    Kept = 0,

    /// <summary>The person does not have the item; nothing was written.</summary>
    NotAssigned = 1,

    /// <summary>The chain failed its last verification, so no content is written until it is restored.</summary>
    ChainBroken = 2,
}
