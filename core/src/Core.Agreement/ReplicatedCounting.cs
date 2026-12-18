namespace Core.Agreement;

/// <summary>How the occurrences of the same message count.</summary>
public enum ReplicatedCounting
{
    /// <summary>Once, by the occurrence of smallest number among those with two readings or more.</summary>
    Once,

    /// <summary>Every occurrence.</summary>
    Every,
}
