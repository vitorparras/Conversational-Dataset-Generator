namespace Core.Agreement;

/// <summary>What was declared about a campaign and changes the numbers measured over it.</summary>
/// <param name="ReplicatedCounting">How the occurrences of the same message count.</param>
/// <param name="Axes">The dimensions of the taxonomy of the campaign, in the order it declares them.</param>
/// <param name="SuggestionOffered">Whether the people were shown a suggestion.</param>
public sealed record CampaignConventions(ReplicatedCounting ReplicatedCounting, IReadOnlyCollection<MeasuredAxis> Axes, bool SuggestionOffered);
