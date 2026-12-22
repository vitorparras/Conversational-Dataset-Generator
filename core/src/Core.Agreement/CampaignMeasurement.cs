namespace Core.Agreement;

/// <summary>Everything measured over a campaign, with every label and without the ones that only accepted a suggestion.</summary>
/// <param name="People">The items read, by how many people read each, the ones of a single reading included.</param>
/// <param name="All">The measures over every reading.</param>
/// <param name="WithoutAccepted">The measures over the readings left once the suggestions accepted unchanged are taken out.</param>
/// <param name="Suggestion">What became of the suggestions.</param>
public sealed record CampaignMeasurement(IReadOnlyList<ItemsOfReadings> People, MeasuredAgreement All, MeasuredAgreement WithoutAccepted, SuggestionUse Suggestion)
{
    /// <summary>How much each person agrees with their own earlier reading, by code; none when no item was drawn to come back.</summary>
    public IReadOnlyList<PersonConsistency> Consistency { get; init; } = [];

    /// <summary>Where the divergence sits; none in a measurement kept before it was taken.</summary>
    public Diagnosis? Diagnosis { get; init; }
}
