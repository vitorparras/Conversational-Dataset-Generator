using Core.Persistence.Custody;

namespace Core.Persistence.Content.Campaigning;

/// <summary>What became of the opening or of the closing of a campaign, with everything that kept it from opening.</summary>
/// <param name="Outcome">What became of it.</param>
public sealed record CampaignResult(CampaignOutcome Outcome)
{
    /// <summary>Every point missing or wrong in the declaration.</summary>
    public IReadOnlyList<CampaignDefect> Defects { get; init; } = [];

    /// <summary>Why the chain did not record the act.</summary>
    public CustodyResult? Refusal { get; init; }
}
