namespace Core.Persistence.Content.Campaigning;

/// <summary>What the domain has now for a campaign to open on.</summary>
/// <param name="Setting">What the running system has in force.</param>
/// <param name="Annotators">Who annotates in the domain, by name.</param>
/// <param name="Items">How many items of the form asked a campaign would take.</param>
/// <param name="AnotherOpen">Whether a campaign is open already.</param>
public sealed record CampaignGround(CampaignSetting Setting, IReadOnlyList<CampaignPerson> Annotators, long Items, bool AnotherOpen)
{
    /// <summary>How many of the items at least two of the people declared have not read, which is where the pairs come from.</summary>
    public int Pairable { get; init; }

    /// <summary>The largest percentage of the items two people can read.</summary>
    public int LargestShare { get; init; } = 100;

    /// <summary>The digest of which items they are, whatever their number.</summary>
    public string ItemsDigest { get; init; } = "";

    /// <summary>The items, each with who of the people declared read it before.</summary>
    internal IReadOnlyDictionary<long, IReadOnlySet<long>> Readers { get; init; } = new Dictionary<long, IReadOnlySet<long>>();
}
