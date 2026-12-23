namespace Core.Persistence.Content.Measuring;

/// <summary>What the arithmetic made of the readings of a campaign, ready to be kept.</summary>
/// <param name="Results">Every result, in one text that is the same for the same readings.</param>
/// <param name="DecimalPlaces">The decimal places the results were rounded to.</param>
/// <param name="BaseDigest">The digest of the readings, in lowercase hexadecimal.</param>
/// <param name="Parts">The counts that must each stay the same or change by the limit before another measurement is kept.</param>
public sealed record MeasuredCampaign(string Results, int DecimalPlaces, string BaseDigest, IReadOnlyList<int> Parts)
{
    /// <summary>How many of the items measured diverged, in what the campaign declared that counts.</summary>
    public int Diverged { get; init; }
}
