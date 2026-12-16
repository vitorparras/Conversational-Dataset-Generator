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

    /// <summary>The person recorded the target since the draft was sent, or the item is emptied; there is nothing left to keep, and nothing was written.</summary>
    Superseded = 3,

    /// <summary>Other writings met this one at every try; nothing was written.</summary>
    Conflicted = 4,
}
