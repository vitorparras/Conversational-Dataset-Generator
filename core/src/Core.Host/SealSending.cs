namespace Core.Host;

/// <summary>How the sending of a seal ended.</summary>
internal enum SealSending
{
    /// <summary>It arrived, and the chain has the record of it.</summary>
    Recorded,

    /// <summary>The destination did not take it.</summary>
    NotDelivered,

    /// <summary>It could not be made or recorded now, which says nothing of the destination and may pass.</summary>
    Interrupted,

    /// <summary>It could not be made or recorded, for a reason that trying again does not mend.</summary>
    Failed,
}
