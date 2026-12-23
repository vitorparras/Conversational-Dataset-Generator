namespace Core.Ingestion.Contracts.Measuring;

/// <summary>
/// What an opinion holds back beside what the other screens had told when it was given: the screen that publishes last hides its number. An answer is never held back, nor the zero it says, so what the
/// answers alone give back stays.
/// </summary>
public static class OpinionCut
{
    /// <summary>The most an opinion holds back: every count but the zeros its answers say.</summary>
    public const int Most = 3;

    /// <summary>How far the opinion holds its counts back: the items of the set and the resolved first, then also the ones left out, then also the ones pending; as little as gives no small group back.</summary>
    /// <param name="opinion">Where the campaign was, with the counts the opinion tells by itself.</param>
    /// <param name="others">What the other screens had told.</param>
    /// <param name="groups">The small groups of the campaign.</param>
    public static int Of(ToldCampaign opinion, IReadOnlyList<CampaignScreen> others, SmallGroups groups)
    {
        ArgumentNullException.ThrowIfNull(opinion);
        ArgumentNullException.ThrowIfNull(others);
        ArgumentNullException.ThrowIfNull(groups);
        return Enumerable.Range(0, Most).Cast<int?>().FirstOrDefault(held => !groups.GivenBackBy(others, new CampaignScreen(Holding(opinion, held!.Value)))) ?? Most;
    }

    /// <summary>The counts an opinion tells once it holds some back.</summary>
    /// <param name="opinion">Where the campaign was, with the counts the opinion tells by itself.</param>
    /// <param name="held">How far it holds them back.</param>
    public static ToldCampaign Holding(ToldCampaign opinion, int held)
    {
        ArgumentNullException.ThrowIfNull(opinion);
        static CampaignNumbers Unless(bool holds, CampaignNumbers number) => holds ? CampaignNumbers.None : number;
        var missing = opinion.Waiting + opinion.Rest - opinion.Open;
        var told = Unless(held > 0, CampaignNumbers.Kept | CampaignNumbers.Resolved) | Unless(held > 1 && opinion.LeftOut > 0, CampaignNumbers.LeftOut)
            | Unless(held > 2 && missing > 0, CampaignNumbers.Missing) | Unless(held > 2 && opinion.Open > 0, CampaignNumbers.Open);
        return opinion with { Told = opinion.Told & told };
    }
}
