namespace Core.Ingestion.Contracts.Measuring;

/// <summary>What one screen told of a campaign at one moment: the progress and the opinion, the counts marked as told; the agreement, the counts of a measurement.</summary>
/// <param name="At">Where the campaign was.</param>
/// <param name="Measured">The counts of the measurement; none of the other two.</param>
public sealed record CampaignScreen(ToldCampaign At, MeasuredCounts? Measured = null)
{
    /// <summary>Each count told, with the items it counts, and whether it is of the agreement alone, or the total of the campaign: those among themselves are weighed when a measurement is kept.</summary>
    internal IEnumerable<(Func<ItemStanding, bool> Counts, long Told, bool Weighed)> Numbers() => Measured is { } measured ? Of(measured) : OfTheCampaign();

    /// <summary>What each count of the campaign counts, whether a screen tells it or hides it.</summary>
    internal static IReadOnlyList<Func<ItemStanding, bool>> Counted { get; } =
        [.. new CampaignScreen(new ToldCampaign(0, 0, 0, 0, (CampaignNumbers)~0)).OfTheCampaign().Select(number => number.Counts)];

    private static IEnumerable<(Func<ItemStanding, bool> Counts, long Told, bool Weighed)> Of(MeasuredCounts measured)
    {
        bool IsMeasured(ItemStanding item) => item.IsTwice && (measured.EveryReplicated || !item.Repeated);
        (Func<ItemStanding, bool> Counts, long? Told)[] all =
        [
            (item => IsMeasured(item) && !item.Undecided, measured.Items),
            (item => IsMeasured(item) && item is { Undecided: false, Diverged: true }, measured.Diverged),
            (item => item.IsSingle, measured.SingleReading),
            (item => IsMeasured(item) && item.Undecided, measured.Undecided),
            (item => item.IsTwice && !IsMeasured(item), measured.Replicated),
        ];
        return all.Where(number => number.Told is not null).Select(number => (number.Counts, number.Told!.Value, true));
    }

    private IEnumerable<(Func<ItemStanding, bool> Counts, long Told, bool Weighed)> OfTheCampaign()
    {
        (Func<ItemStanding, bool> Counts, long Told, CampaignNumbers Number)[] all =
        [
            (item => item.IsDecided, At.Decided, CampaignNumbers.Decided),
            (item => item.IsWaiting, At.Waiting, CampaignNumbers.Waiting),
            (item => item.IsTwice, At.Twice, CampaignNumbers.Twice),
            (item => !item.IsDecided && !item.IsWaiting, At.Rest, CampaignNumbers.Rest),
            (_ => true, At.Items, CampaignNumbers.Items),
            (item => item.IsWaiting || item.Stage is ItemStage.Unread, At.Waiting + At.Rest - At.Open, CampaignNumbers.Missing),
            (item => item is { Stage: ItemStage.Compared, Diverged: true }, At.Open, CampaignNumbers.Open),
            (item => item is { Stage: ItemStage.Resolved, Left: false }, At.Resolved, CampaignNumbers.Resolved),
            (item => !item.IsLeftOut, At.Items - At.LeftOut, CampaignNumbers.Kept),
            (item => item.IsLeftOut, At.LeftOut, CampaignNumbers.LeftOut),
        ];
        return all.Where(number => At.Told.HasFlag(number.Number)).Select(number => (number.Counts, number.Told, number.Number is CampaignNumbers.Items));
    }
}
