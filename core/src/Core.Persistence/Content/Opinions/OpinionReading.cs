namespace Core.Persistence.Content.Opinions;

/// <summary>The opinions on the last campaign of the domain, as they were read.</summary>
/// <param name="Outcome">What became of the reading.</param>
public sealed record OpinionReading(OpinionOutcome Outcome)
{
    /// <summary>The campaign; none unless they were read.</summary>
    public OpinionCampaign? Campaign { get; init; }

    /// <summary>The opinions, the first one first; none before the first.</summary>
    public IReadOnlyList<KeptOpinion> Kept { get; init; } = [];

    /// <summary>Whether the last opinion is of the set as it is.</summary>
    public bool IsCurrent { get; init; }

    /// <summary>The items of the campaign, handed only to who curates and only while the last opinion is of them.</summary>
    public IReadOnlyList<StandingItem> Items { get; init; } = [];

    /// <summary>Whether who read evaluates the domain, and may ask for another opinion.</summary>
    public bool ByTheEvaluation { get; init; }
}
