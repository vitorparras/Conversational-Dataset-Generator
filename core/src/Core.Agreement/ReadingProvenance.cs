namespace Core.Agreement;

/// <summary>How the categories of a reading relate to the suggestion the person was shown.</summary>
public enum ReadingProvenance
{
    /// <summary>Nothing of a suggestion is in it, or none was shown.</summary>
    Created,

    /// <summary>It is the suggestion, unchanged.</summary>
    Accepted,

    /// <summary>It is the suggestion, changed in part.</summary>
    Corrected,
}
