namespace Core.Persistence.Content.Assigning;

/// <summary>What became of an assignment a person asked for, or of its removal.</summary>
public enum AssignmentOutcome
{
    /// <summary>Assigned, with its event.</summary>
    Assigned = 0,

    /// <summary>Removed, with its event; the annotations of the person stay.</summary>
    Removed = 1,

    /// <summary>The person already has the item; nothing was written.</summary>
    AlreadyAssigned = 2,

    /// <summary>The person does not have the item; nothing was written.</summary>
    NotAssigned = 3,

    /// <summary>The domain holds no accepted item with that identifier, or it was emptied.</summary>
    ItemNotFound = 4,

    /// <summary>The person does not annotate in the domain: refused, and the refusal is in the chain.</summary>
    WithoutGrant = 5,

    /// <summary>The chain did not record the event, so nothing was written.</summary>
    NotRecorded = 6,
}
