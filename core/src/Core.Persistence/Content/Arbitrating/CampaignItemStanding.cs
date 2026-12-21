namespace Core.Persistence.Content.Arbitrating;

/// <summary>An item of a campaign, where it stands and its divergence.</summary>
/// <param name="ItemId">The item.</param>
/// <param name="State">Where it stands.</param>
/// <param name="DivergenceId">Its divergence, resolved or not; null when none was opened.</param>
public sealed record CampaignItemStanding(long ItemId, CampaignItemState State, long? DivergenceId)
{
    /// <summary>Where an item stands, from what is recorded of it.</summary>
    /// <param name="diverged">Whether a divergence was opened.</param>
    /// <param name="chosen">Whether the resolution chose a reading; null with no resolution.</param>
    /// <param name="read">Whether everyone it is assigned to read it.</param>
    /// <param name="decided">Whether any of its independent readings decided.</param>
    internal static CampaignItemState StateOf(bool diverged, bool? chosen, bool read, bool decided) => (diverged, chosen, read, decided) switch
    {
        (true, null, _, _) => CampaignItemState.InDivergence,
        (true, true, _, _) => CampaignItemState.Resolved,
        (true, false, _, _) => CampaignItemState.Undecidable,
        (_, _, false, _) => CampaignItemState.AwaitingReading,
        (_, _, _, false) => CampaignItemState.Undecidable,
        _ => CampaignItemState.NoDivergence,
    };
}
