using Core.Persistence.Content.Campaigning;

namespace Core.Persistence.Content.Assigning;

/// <summary>What became of asking who a code of a campaign is.</summary>
/// <param name="Outcome">What became of it; the name comes only once it is recorded.</param>
/// <param name="Name">The name of the person.</param>
/// <param name="At">When it was looked up.</param>
public sealed record LabelLookup(CampaignOutcome Outcome, string? Name = null, DateTimeOffset At = default);
