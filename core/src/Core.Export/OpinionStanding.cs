namespace Core.Export;

/// <summary>How the last opinion on the set of the campaign stands.</summary>
public enum OpinionStanding
{
    /// <summary>None was given.</summary>
    None,

    /// <summary>The set changed after it.</summary>
    Outdated,

    /// <summary>It is of the set as it is, and says the set is not ready.</summary>
    NotReady,

    /// <summary>It is of the set as it is, and says the set is ready.</summary>
    Ready,
}
