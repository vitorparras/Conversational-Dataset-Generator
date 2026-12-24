namespace Core.Agreement;

/// <summary>What a measurement tells, with everything that would give away a small count, or one that changed little, already taken out.</summary>
public sealed record ShownMeasurement
{
    /// <summary>The observed agreement on the whole set.</summary>
    public required ShownResult Total { get; init; }

    /// <summary>The observed agreement with credit for the common part.</summary>
    public required ShownResult Partial { get; init; }

    /// <summary>The coefficient of the campaign, beyond chance; hidden when the base changed by a few items since a measurement before.</summary>
    public required ShownResult Alpha { get; init; }

    /// <summary>The observed agreement on the principal, over the items it can be compared in.</summary>
    public required ShownResult Principal { get; init; }

    /// <summary>The observed agreement along each dimension.</summary>
    public required IReadOnlyList<ShownRow> Dimensions { get; init; }

    /// <summary>The items with one reading.</summary>
    public required ShownResult SingleReading { get; init; }

    /// <summary>The items somebody did not decide.</summary>
    public required ShownResult Undecided { get; init; }

    /// <summary>The items another occurrence of the same message stands for.</summary>
    public required ShownResult Replicated { get; init; }

    /// <summary>The items left out of the principal, for one being chosen and the other derived from a tie.</summary>
    public required ShownResult ChosenAgainstTied { get; init; }

    /// <summary>The total, the partial and the coefficient once the suggestions accepted unchanged are taken out, in this order.</summary>
    public required IReadOnlyList<ShownResult> WithoutAccepted { get; init; }

    /// <summary>For each category, how often who used it was followed, over the items where somebody did.</summary>
    public required IReadOnlyList<ShownRow> Categories { get; init; }

    /// <summary>The principals exchanged that may be told, the most frequent first.</summary>
    public required IReadOnlyList<ShownRow> Swaps { get; init; }

    /// <summary>Whether others may be hidden; that there are none is hidden too when it would give something away.</summary>
    public required bool HidesSwaps { get; init; }

    /// <summary>The principal between each two people.</summary>
    public required IReadOnlyList<ShownRow> Pairs { get; init; }

    /// <summary>What each person used, by person and category.</summary>
    public required IReadOnlyList<ShownRow> Uses { get; init; }

    /// <summary>Each person against themselves, over the items that came back.</summary>
    public required IReadOnlyList<ShownRow> Consistency { get; init; }
}
