using System.Collections.ObjectModel;

namespace Core.Persistence.Content.Measuring;

/// <summary>The original independent readings of a campaign, the second ones of the items that came back, and what was declared about it that changes the numbers.</summary>
/// <param name="Readings">The readings, in any order.</param>
/// <param name="AxisValues">Every value the version of the taxonomy admits along each dimension, as the dimension, a slash and the value, in the order it declares them.</param>
/// <param name="Suggestion">Whether the campaign showed a suggestion.</param>
/// <param name="EveryReplicated">Whether every occurrence of the same message counts, instead of one.</param>
public sealed record CampaignReadings(IReadOnlyList<CampaignReading> Readings, IReadOnlyList<string> AxisValues, bool Suggestion, bool EveryReplicated)
{
    /// <summary>How many items were drawn to come back to each person, by their code in the campaign.</summary>
    public IReadOnlyDictionary<string, int> Returning { get; init; } = ReadOnlyDictionary<string, int>.Empty;

    /// <summary>The identifiers of the categories the version of the taxonomy has, each without its parent.</summary>
    public IReadOnlyList<string> Categories { get; init; } = [];

    /// <summary>What counts when two readings are compared.</summary>
    public CountedInDivergence Counted { get; init; } = new(Categories: true, Principal: true, Axes: true);
}
