namespace Core.Ingestion.Contracts.Measuring;

/// <summary>Where a campaign was at one moment, and which of these counts the progress, or the opinion, told of it.</summary>
/// <param name="Decided">The items everyone read, with no divergence left.</param>
/// <param name="Waiting">The items someone read and someone did not yet.</param>
/// <param name="Twice">The items more than one person read.</param>
/// <param name="Items">The items of the campaign that still have their text.</param>
/// <param name="Told">The counts told; none when the progress was not read at that moment.</param>
public sealed record ToldCampaign(long Decided, long Waiting, long Twice, long Items, CampaignNumbers Told = CampaignNumbers.None)
{
    private const int Width = 8;

    /// <summary>The items whose divergence waits, which only the opinion counts, like the two after it; zero where none is told.</summary>
    public long Open { get; init; }

    /// <summary>The items whose divergence was resolved by choosing a reading.</summary>
    public long Resolved { get; init; }

    /// <summary>The items left out for a reason, of the ones that still have their text.</summary>
    public long LeftOut { get; init; }

    /// <summary>The rest of the items: the ones nobody read, and the divergences still open.</summary>
    public long Rest => Items - Decided - Waiting;

    /// <summary>The campaigns kept one after the other in whole numbers, as <see cref="Kept"/> writes them.</summary>
    /// <param name="kept">Eight numbers for each.</param>
    public static IReadOnlyList<ToldCampaign> Read(IReadOnlyList<int> kept)
    {
        ArgumentNullException.ThrowIfNull(kept);
        return [.. kept.Chunk(Width).Select(one => new ToldCampaign(one[0], one[1], one[2], one[3], (CampaignNumbers)one[4]) { Open = one[5], Resolved = one[6], LeftOut = one[7] })];
    }

    /// <summary>The campaigns as whole numbers, one after the other.</summary>
    /// <param name="campaigns">The campaigns, in the order they are kept.</param>
    public static int[] Kept(params IReadOnlyCollection<ToldCampaign> campaigns)
    {
        ArgumentNullException.ThrowIfNull(campaigns);
        return [.. campaigns.SelectMany(one => new[] { one.Decided, one.Waiting, one.Twice, one.Items, (long)one.Told, one.Open, one.Resolved, one.LeftOut }).Select(number => checked((int)number))];
    }

    /// <summary>A count, when it was told.</summary>
    /// <param name="number">Which one.</param>
    /// <param name="count">The count.</param>
    public long? Shown(CampaignNumbers number, long count) => Told.HasFlag(number) ? count : null;
}
