using Core.Ingestion.Contracts.Measuring;

namespace Core.Persistence.Content.Measuring;

/// <summary>What was known of the campaign when it was measured.</summary>
/// <param name="Diverged">How many of the items measured diverged.</param>
/// <param name="At">Where the campaign was.</param>
/// <param name="Others">What the progress was telling, the last publication first and then the one before it, and what the last opinions told; none when nothing was told yet.</param>
public sealed record MeasurementSurroundings(int Diverged, ToldCampaign At, IReadOnlyList<ToldCampaign> Others)
{
    internal static MeasurementSurroundings Read(int[] kept)
    {
        var told = ToldCampaign.Read([.. kept.Skip(1)]);
        return new(kept[0], told[0], [.. told.Skip(1)]);
    }

    internal int[] Kept() => [Diverged, .. ToldCampaign.Kept([At, .. Others])];
}
