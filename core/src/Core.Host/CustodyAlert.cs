namespace Core.Host;

/// <summary>A condition of the chain of custody that is warned by e-mail when it comes to stand.</summary>
internal enum CustodyAlert
{
    /// <summary>The periodic verification found the chain broken, or writing still blocked by a verification that failed.</summary>
    ChainBroken,

    /// <summary>The seal of the manual situation was never recorded, or the last is older than the limit.</summary>
    SealOverdue,
}
