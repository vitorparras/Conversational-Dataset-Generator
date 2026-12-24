namespace Core.Persistence.Content.Campaigning;

/// <summary>What the curation declares of a campaign before anyone annotates; what was left out is null, and the rule says so.</summary>
public sealed record CampaignDeclaration
{
    /// <summary>The form of the material the campaign is about, by its code.</summary>
    public string? Form { get; init; }

    /// <summary>Who annotates; choosing a person declares that they are trained and qualified.</summary>
    public IReadOnlyList<long> People { get; init; } = [];

    /// <summary>The share of the items two people read, from 0 to 100.</summary>
    public int? PairPercent { get; init; }

    /// <summary>The share of each person's items that goes back to them, from 0 to 100.</summary>
    public int? RepeatPercent { get; init; }

    /// <summary>After how many days an item goes back to the same person.</summary>
    public int? RepeatDays { get; init; }

    /// <summary>Whether a difference in the categories is a divergence.</summary>
    public bool CountsCategories { get; init; }

    /// <summary>Whether a difference in the principal category is a divergence.</summary>
    public bool CountsPrincipal { get; init; }

    /// <summary>Whether a difference in the dimensions is a divergence.</summary>
    public bool CountsAxes { get; init; }

    /// <summary>Whether the suggestion is shown to who annotates.</summary>
    public bool? Suggestion { get; init; }

    /// <summary>When the campaign ends.</summary>
    public CampaignStop? Stop { get; init; }

    /// <summary>The day it ends, when it ends at a date.</summary>
    public DateOnly? StopOn { get; init; }

    /// <summary>The floor of agreement in hundredths, from 0 to 100; it only informs.</summary>
    public int? FloorPercent { get; init; }

    /// <summary>What was shown of the domain when it was reviewed; null when no review came before, or for a campaign read back.</summary>
    public CampaignReviewed? Reviewed { get; init; }
}
