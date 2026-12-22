namespace Core.Agreement;

/// <summary>Why a result is not shown.</summary>
public enum Concealment
{
    /// <summary>It is shown.</summary>
    None,

    /// <summary>It covers few items.</summary>
    Small,

    /// <summary>It covers enough of them, and would give away a few: by what changed since another measurement, or by closing a sum with one that is hidden.</summary>
    Together,
}
