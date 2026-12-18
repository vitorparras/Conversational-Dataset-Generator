namespace Core.Agreement;

/// <summary>The agreement of a campaign on the set of categories, discounted of chance, for any number of readings per item.</summary>
/// <param name="Base">The items measured and the ones left out.</param>
/// <param name="Items">The items measured, by how many readings each has.</param>
/// <param name="Uniform">With the uniform distance: every disagreement weighs the same.</param>
/// <param name="Overlap">With the distance of the partial agreement: sets that overlap are closer.</param>
public sealed record CampaignAlpha(AgreementBase Base, IReadOnlyList<ItemsOfReadings> Items, AlphaCoefficient Uniform, AlphaCoefficient Overlap)
{
    /// <summary>The denominator: the readings that entered.</summary>
    public int Readings => Items.Sum(items => items.Readings * items.Items);
}
