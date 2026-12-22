namespace Core.Agreement;

/// <summary>Why a result is not shown.</summary>
public enum Concealment
{
    /// <summary>It is shown.</summary>
    None,

    /// <summary>It covers few items, and no sum it is a part of is known.</summary>
    Small,

    /// <summary>It would give away a few items: by what changed since another measurement, by what another screen already told, or by being of a known sum with a small one, whichever of them it is.</summary>
    Together,
}
