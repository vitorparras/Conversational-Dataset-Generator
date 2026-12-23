namespace Core.Ingestion.Contracts.Measuring;

/// <summary>How far the reading of an item went.</summary>
internal enum ItemStage
{
    /// <summary>Nobody read it.</summary>
    Unread,

    /// <summary>It is of one person, who read it.</summary>
    Alone,

    /// <summary>It is of two people, and one read it.</summary>
    Waiting,

    /// <summary>The two read it.</summary>
    Compared,

    /// <summary>The two read it apart, and the divergence was resolved.</summary>
    Resolved,
}
