namespace Core.Ingestion.Contracts.Measuring;

/// <summary>
/// Which counts of the campaign the progress tells when it publishes them. A count above zero and below the limit hides, and with it as few others as leave no small group to be given back by the
/// sums and the differences with what the progress told before and what the agreement and the opinion tell. The total of the campaign goes only when hiding the others is not enough.
/// </summary>
public static class ProgressCut
{
    /// <summary>The counts told, the decided and the read twice kept before the others, and the larger of the waiting and the rest before the smaller.</summary>
    /// <param name="now">The counts to publish.</param>
    /// <param name="before">The ones of the last publication, with what it told; none before the first.</param>
    /// <param name="others">What the agreement and the opinion tell.</param>
    /// <param name="groups">The small groups of the campaign.</param>
    public static CampaignNumbers Of(ToldCampaign now, ToldCampaign? before, IReadOnlyList<CampaignScreen> others, SmallGroups groups)
    {
        ArgumentNullException.ThrowIfNull(now);
        ArgumentNullException.ThrowIfNull(others);
        ArgumentNullException.ThrowIfNull(groups);
        const CampaignNumbers Decided = CampaignNumbers.Decided, Twice = CampaignNumbers.Twice, Both = CampaignNumbers.Waiting | CampaignNumbers.Rest;
        var larger = now.Waiting > now.Rest ? CampaignNumbers.Waiting : CampaignNumbers.Rest;
        CampaignNumbers[] choices = [Decided | Both | Twice, Decided | Twice, Decided | Both, larger | Twice, (Both & ~larger) | Twice, Decided, Twice, larger, Both & ~larger, CampaignNumbers.None];
        var sizable = Sizable(now, groups.Limit);

        // shortcut: one publication before, since the ways an item may go grow with each moment; weigh more when a sum over an older one is found.
        CampaignScreen[] beside = [.. before is null ? Array.Empty<CampaignScreen>() : [new CampaignScreen(before)], .. others];

        // With the decided too few to tell, the choices that keep them would leave the waiting and the rest together, which give them back, or neither.
        CampaignNumbers[] left = [.. choices.Where(choice => sizable.HasFlag(Decided) || !choice.HasFlag(Decided))];
        return left.Select(choice => choice | CampaignNumbers.Items).Concat(left).Select(choice => choice & sizable)
            .FirstOrDefault(told => !groups.GivenBackBy(beside, new CampaignScreen(now with { Told = told })));
    }

    /// <summary>The counts that are zero or reach the limit.</summary>
    /// <param name="counts">The counts of the campaign.</param>
    /// <param name="limit">The limit of the small slice of the domain.</param>
    public static CampaignNumbers Sizable(ToldCampaign counts, int limit)
    {
        ArgumentNullException.ThrowIfNull(counts);
        CampaignNumbers Of(CampaignNumbers number, long count) => count == 0 || count >= limit ? number : CampaignNumbers.None;
        return Of(CampaignNumbers.Decided, counts.Decided) | Of(CampaignNumbers.Waiting, counts.Waiting) | Of(CampaignNumbers.Twice, counts.Twice) | Of(CampaignNumbers.Items, counts.Items)
            | Of(CampaignNumbers.Rest, counts.Rest);
    }
}
