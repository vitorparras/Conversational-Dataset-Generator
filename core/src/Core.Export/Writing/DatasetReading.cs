namespace Core.Export.Writing;

/// <summary>What one person said of an item, or of a whole conversation when it names no item.</summary>
public sealed record DatasetReading
{
    public string? Item { get; init; }
    public long? Conversation { get; init; }

    /// <summary>The code of the person in the campaign, the only name they have here.</summary>
    public required string Person { get; init; }
    public bool IsSecondPass { get; init; }

    /// <summary>Whether it was made without knowing another reading of the same item.</summary>
    public bool IsIndependent { get; init; } = true;
    public bool HadSuggestion { get; init; }
    public IReadOnlyList<string> Categories { get; init; } = [];
    public string? Principal { get; init; }

    /// <summary>Whether a tie gave the principal, instead of the person choosing it: the two kinds are never compared.</summary>
    public required bool IsPrincipalDerived { get; init; }

    /// <summary>The values of the dimensions, each as axis and value.</summary>
    public IReadOnlyList<string> AxisValues { get; init; } = [];
    public string? UndecidedReason { get; init; }
    public IReadOnlyList<DatasetSupport> Support { get; init; } = [];
    public bool IsSupportedByTheWhole { get; init; }
    public DatasetScope? Scope { get; init; }
}
