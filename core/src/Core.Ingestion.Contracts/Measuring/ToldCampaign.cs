namespace Core.Ingestion.Contracts.Measuring;

/// <summary>Where a campaign was at one moment, and which of these counts the progress told of it.</summary>
/// <param name="Decided">The items everyone read, with no divergence left.</param>
/// <param name="Waiting">The items someone read and someone did not yet.</param>
/// <param name="Twice">The items more than one person read.</param>
/// <param name="Items">The items of the campaign that still have their text.</param>
/// <param name="Told">The counts told; none when the progress was not read at that moment.</param>
public sealed record ToldCampaign(long Decided, long Waiting, long Twice, long Items, CampaignNumbers Told = CampaignNumbers.None)
{
    private const int Width = 5;

    /// <summary>The rest of the items: the ones nobody read, and the divergences still open.</summary>
    public long Rest => Items - Decided - Waiting;

    /// <summary>The campaigns kept one after the other in whole numbers, as <see cref="Kept"/> writes them.</summary>
    /// <param name="kept">Five numbers for each.</param>
    public static IReadOnlyList<ToldCampaign> Read(IReadOnlyList<int> kept)
    {
        ArgumentNullException.ThrowIfNull(kept);
        return [.. kept.Chunk(Width).Select(one => new ToldCampaign(one[0], one[1], one[2], one[3], (CampaignNumbers)one[4]))];
    }

    /// <summary>The campaigns as whole numbers, one after the other.</summary>
    /// <param name="campaigns">The campaigns, in the order they are kept.</param>
    public static int[] Kept(params IReadOnlyCollection<ToldCampaign> campaigns)
    {
        ArgumentNullException.ThrowIfNull(campaigns);
        return [.. campaigns.SelectMany(one => new[] { checked((int)one.Decided), checked((int)one.Waiting), checked((int)one.Twice), checked((int)one.Items), (int)one.Told })];
    }

    /// <summary>A count, when it was told.</summary>
    /// <param name="number">Which one.</param>
    /// <param name="count">The count.</param>
    public long? Shown(CampaignNumbers number, long count) => Told.HasFlag(number) ? count : null;
}
