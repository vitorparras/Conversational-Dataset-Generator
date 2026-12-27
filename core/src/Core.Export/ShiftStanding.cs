namespace Core.Export;

/// <summary>How the shift of the dates of the domain stands. The export only reads it, and never draws one.</summary>
public enum ShiftStanding
{
    /// <summary>The domain holds none yet.</summary>
    NotDrawn,

    /// <summary>The domain holds one that does not open.</summary>
    Lost,

    /// <summary>The master key was not read, so nothing is known of it.</summary>
    Unread,

    /// <summary>The domain holds one, and it opens.</summary>
    Kept,
}
