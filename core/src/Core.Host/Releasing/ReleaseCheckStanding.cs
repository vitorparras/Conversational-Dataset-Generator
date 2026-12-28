namespace Core.Host.Releasing;

/// <summary>How one check of a production went.</summary>
internal enum ReleaseCheckStanding
{
    /// <summary>It passed.</summary>
    Passed = 0,

    /// <summary>It is being made.</summary>
    Current = 1,

    /// <summary>It stopped the production.</summary>
    Failed = 2,

    /// <summary>It was not made, or the production stopped before it was known.</summary>
    NotMade = 3,
}
