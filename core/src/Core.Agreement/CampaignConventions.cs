using System.Collections.ObjectModel;

namespace Core.Agreement;

/// <summary>What was declared about a campaign and changes the numbers measured over it.</summary>
/// <param name="ReplicatedCounting">How the occurrences of the same message count.</param>
/// <param name="Axes">The dimensions of the taxonomy of the campaign, in the order it declares them.</param>
/// <param name="SuggestionOffered">Whether the people were shown a suggestion.</param>
public sealed record CampaignConventions(ReplicatedCounting ReplicatedCounting, IReadOnlyCollection<MeasuredAxis> Axes, bool SuggestionOffered)
{
    /// <summary>How many items were drawn to come back to each person, by their code; the person with none is absent.</summary>
    public IReadOnlyDictionary<string, int> Returning { get; init; } = ReadOnlyDictionary<string, int>.Empty;

    /// <summary>The codes of the categories of the taxonomy of the campaign, so that one nobody used is told.</summary>
    public IReadOnlyCollection<string> Categories { get; init; } = [];
}
