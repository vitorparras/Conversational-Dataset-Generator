namespace Core.Persistence.Content.Campaigning;

/// <summary>What two people read in a campaign, beside what was declared and over how many items.</summary>
/// <param name="SharePercent">The percentage of the items declared for two people.</param>
/// <param name="Items">The items of the campaign, over which the percentage is taken.</param>
/// <param name="Pairable">The items the pairs could be drawn from: the ones at least two people of the campaign had not read.</param>
/// <param name="Drawn">The items drawn for two people.</param>
/// <param name="ReadTwice">The items two people annotated in the campaign.</param>
public sealed record CampaignPairing(int SharePercent, int Items, int Pairable, int Drawn, int ReadTwice)
{
    /// <summary>Every category of the version of the campaign, in its order, also the ones that no item drawn has.</summary>
    public required IReadOnlyList<PairedCategory> Categories { get; init; }
}
