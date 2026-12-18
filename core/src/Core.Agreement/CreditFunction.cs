namespace Core.Agreement;

/// <summary>How two readings turn into a credit from zero to one.</summary>
public enum CreditFunction
{
    /// <summary>One when equal, zero otherwise: as a distance, the uniform one, where every disagreement weighs the same.</summary>
    Equality,

    /// <summary>The categories both marked over the categories either marked.</summary>
    Jaccard,

    /// <summary>One when both limits are within the tolerance told beside the result, zero otherwise.</summary>
    WithinTolerance,
}
