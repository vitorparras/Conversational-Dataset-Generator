namespace Core.Agreement;

/// <summary>How two readings turn into a credit from zero to one.</summary>
public enum CreditFunction
{
    /// <summary>One when equal, zero otherwise.</summary>
    Equality,

    /// <summary>The categories both marked over the categories either marked.</summary>
    Jaccard,
}
