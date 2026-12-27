namespace Core.Persistence.Content.Exporting;

/// <summary>What one person said of an item, or of a whole material when it names no item.</summary>
/// <param name="Item">The code of the item.</param>
/// <param name="Batch">The material read as a whole, by a number that never leaves; none when it is of an item.</param>
/// <param name="Person">The code of the person in the campaign.</param>
public sealed record GatheredReading(string? Item, long? Batch, string Person)
{
    /// <summary>Whether the item came back to the same person.</summary>
    public bool IsSecondPass { get; init; }

    /// <summary>Whether it was made without knowing another reading of the same item.</summary>
    public bool IsIndependent { get; init; }

    /// <summary>Whether its label came from a suggestion, taken as it was or changed.</summary>
    public bool HadSuggestion { get; init; }

    /// <summary>The categories; none when undecided.</summary>
    public IReadOnlyList<string> Categories { get; init; } = [];

    /// <summary>The principal category; none when undecided.</summary>
    public string? Principal { get; init; }

    /// <summary>Whether a tie gave the principal.</summary>
    public required bool IsPrincipalDerived { get; init; }

    /// <summary>The value of each axis, as axis and value.</summary>
    public IReadOnlyList<string> AxisValues { get; init; } = [];

    /// <summary>Why the person did not decide.</summary>
    public string? UndecidedReason { get; init; }

    /// <summary>The spans that support it, but the ones left behind by a new text.</summary>
    public IReadOnlyList<GatheredSupport> Support { get; init; } = [];

    /// <summary>Whether the support is the whole it is of.</summary>
    public bool IsSupportedByTheWhole { get; init; }

    /// <summary>How much of the material the person had read.</summary>
    public required GatheredScope Scope { get; init; }
}
