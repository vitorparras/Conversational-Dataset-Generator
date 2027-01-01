namespace Core.Agreement;

/// <summary>An item of a campaign, with what is recorded of it, which is all that places it.</summary>
/// <param name="Id">The item.</param>
/// <param name="Asked">How many people the campaign asked to read it.</param>
public sealed record ReadinessItem(long Id, int Asked)
{
    /// <summary>What the reason of an item is when it lost its text.</summary>
    public const string Emptied = "emptied";

    /// <summary>What the reason of an item is when its arbitration found that neither reading fits.</summary>
    public const string Neither = "neither";

    /// <summary>What the reason of an item is when its readings gave different reasons for not deciding.</summary>
    public const string Several = "several";

    /// <summary>What comes before a reason of the taxonomy, which is any code the domain declares.</summary>
    public const string OfTheTaxonomy = "reason:";

    public bool IsEmptied { get; init; }

    /// <summary>How many people read it; of an item asked of more than one, only the readings independent of each other.</summary>
    public int Readers { get; init; }

    public bool Diverged { get; init; }

    /// <summary>Whether the resolution of its divergence chose a reading that decided; none while it waits.</summary>
    public bool? Chosen { get; init; }

    /// <summary>Whether any of its readings decided.</summary>
    public bool Decided { get; init; }

    /// <summary>The reasons for not deciding, of the resolution or of the reading it chose when there is one and of the readings when not, each once.</summary>
    public IReadOnlyList<string> Reasons { get; init; } = [];

    public ItemReadiness State => this switch
    {
        { IsEmptied: true } => ItemReadiness.Excluded,
        { Readers: 0 } => ItemReadiness.Unread,
        _ when Readers < Asked => ItemReadiness.Partial,
        { Diverged: true, Chosen: null } => ItemReadiness.Open,
        { Diverged: true, Chosen: true } => ItemReadiness.Resolved,
        { Diverged: false, Decided: true } => ItemReadiness.Settled,
        _ => ItemReadiness.Excluded,
    };

    /// <summary>Why it is left out, as a code; none when it is not, or when nothing recorded says why.</summary>
    public string? Reason => State is not ItemReadiness.Excluded
        ? null
        : this switch
        {
            { IsEmptied: true } => Emptied,
            { Reasons: [var only] } => OfTheTaxonomy + only,
            { Reasons.Count: > 1 } => Several,
            { Diverged: true } => Neither,
            _ => null,
        };
}
