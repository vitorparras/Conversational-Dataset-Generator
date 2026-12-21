namespace Core.Persistence.Content.Measuring;

/// <summary>The original independent readings of a campaign, and what was declared about it that changes the numbers.</summary>
/// <param name="Readings">The readings, in any order.</param>
/// <param name="AxisValues">Every value the version of the taxonomy admits along each dimension, as the dimension, a slash and the value, in the order it declares them.</param>
/// <param name="Suggestion">Whether the campaign showed a suggestion.</param>
/// <param name="EveryReplicated">Whether every occurrence of the same message counts, instead of one.</param>
public sealed record CampaignReadings(IReadOnlyList<CampaignReading> Readings, IReadOnlyList<string> AxisValues, bool Suggestion, bool EveryReplicated);
