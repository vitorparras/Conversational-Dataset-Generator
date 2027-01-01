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

    // Kept with what was told, it says that the places of the divergences, which the progress never counts, hold the largest total told and whether it fell.
    private const int AfterATotal = 1024;

    // Kept with what was told too: an opinion kept before this was is read without it.
    private const int ChosenOut = 2048;

    /// <summary>The items whose divergence waits, which only the opinion counts, like the two after it; zero where none is told.</summary>
    public long Open { get; init; }

    /// <summary>The items whose divergence was resolved by choosing a reading that decided, or any reading without <see cref="LeavesChosenOut"/>.</summary>
    public long Resolved { get; init; }

    /// <summary>The items left out for a reason, of the ones that still have their text.</summary>
    public long LeftOut { get; init; }

    /// <summary>Whether the items whose resolution chose a reading that did not decide are among the ones left out; without it, they are among the resolved.</summary>
    public bool LeavesChosenOut { get; init; }

    /// <summary>The largest total the progress told before this reading, on the screens or not any more; zero with none.</summary>
    public long Highest { get; init; }

    /// <summary>Whether the progress had said before this reading that the total fell.</summary>
    public bool Fallen { get; init; }

    /// <summary>Whether this reading says that the total had already been larger: the notice of the screen and the rule that hides the counts both start from it.</summary>
    public bool SaysFell => Fallen || (Told.HasFlag(CampaignNumbers.Items) && Items < Highest);

    /// <summary>The rest of the items: the ones nobody read, and the divergences still open.</summary>
    public long Rest => Items - Decided - Waiting;

    private long Marked => (long)Told | (LeavesChosenOut ? ChosenOut : 0L);

    /// <summary>The campaigns kept one after the other in whole numbers, as <see cref="Kept"/> writes them.</summary>
    /// <param name="kept">Eight numbers for each.</param>
    public static IReadOnlyList<ToldCampaign> Read(IReadOnlyList<int> kept)
    {
        ArgumentNullException.ThrowIfNull(kept);
        return [.. kept.Chunk(Width).Select(one => (After: (one[4] & AfterATotal) != 0, Told: new ToldCampaign(one[0], one[1], one[2], one[3], (CampaignNumbers)(one[4] & ~(AfterATotal | ChosenOut))) { LeavesChosenOut = (one[4] & ChosenOut) != 0 }, Kept: one))
            .Select(one => one.After ? one.Told with { Highest = one.Kept[5], Fallen = one.Kept[6] != 0 } : one.Told with { Open = one.Kept[5], Resolved = one.Kept[6], LeftOut = one.Kept[7] })];
    }

    /// <summary>The campaigns as whole numbers, one after the other.</summary>
    /// <param name="campaigns">The campaigns, in the order they are kept.</param>
    public static int[] Kept(params IReadOnlyCollection<ToldCampaign> campaigns)
    {
        ArgumentNullException.ThrowIfNull(campaigns);
        return [.. campaigns.SelectMany(one => (long[])[one.Decided, one.Waiting, one.Twice, one.Items, .. one.Highest == 0
            ? (long[])[one.Marked, one.Open, one.Resolved, one.LeftOut]
            : [(long)one.Told | AfterATotal, one.Highest, Convert.ToInt64(one.Fallen), 0]]).Select(number => checked((int)number))];
    }

    /// <summary>This reading of the progress with what the ones before it said of the total.</summary>
    /// <param name="before">The readings kept, the last one first; none before the first.</param>
    public ToldCampaign After(IReadOnlyCollection<ToldCampaign> before)
    {
        ArgumentNullException.ThrowIfNull(before);
        var highest = before.Select(one => Math.Max(one.Highest, one.Shown(CampaignNumbers.Items, one.Items) ?? 0)).DefaultIfEmpty().Max();
        return this with { Highest = highest, Fallen = before.Any(one => (one with { Highest = highest }).SaysFell) };
    }

    /// <summary>A count, when it was told.</summary>
    /// <param name="number">Which one.</param>
    /// <param name="count">The count.</param>
    public long? Shown(CampaignNumbers number, long count) => Told.HasFlag(number) ? count : null;
}
