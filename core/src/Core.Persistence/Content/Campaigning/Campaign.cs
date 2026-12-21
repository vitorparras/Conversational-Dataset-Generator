namespace Core.Persistence.Content.Campaigning;

/// <summary>A campaign as it was declared, which never changes, with when it opened and closed and how far its reading went.</summary>
/// <param name="Id">The identifier of the campaign.</param>
/// <param name="Number">Its number among the campaigns of the domain, from one.</param>
/// <param name="TaxonomyVersion">The version of the taxonomy it froze.</param>
/// <param name="Declared">What was declared.</param>
public sealed record Campaign(long Id, int Number, string TaxonomyVersion, CampaignDeclaration Declared)
{
    /// <summary>When it was opened.</summary>
    public required DateTimeOffset OpenedAt { get; init; }

    /// <summary>When it was closed, or null while it is open.</summary>
    public DateTimeOffset? ClosedAt { get; init; }

    /// <summary>How many items still lacked a reading when it was closed, or null while it is open.</summary>
    public int? LackedAtClosing { get; init; }

    /// <summary>Whether an item was still in divergence when it was closed; false while it is open.</summary>
    public bool DivergedAtClosing { get; init; }

    /// <summary>Who annotates in it, by name.</summary>
    public IReadOnlyList<CampaignPerson> People { get; init; } = [];

    /// <summary>How many items it opened with, which an item emptied later does not change.</summary>
    public int Items { get; init; }

    /// <summary>How far its reading went, over the items that still have their text.</summary>
    public CampaignProgress Progress { get; init; } = new(0, 0);

    /// <summary>Whether a divergence nobody resolved keeps it from its end, or kept it when it was closed; never so for one that ends on a day.</summary>
    public bool HeldByDivergence => Declared.StopOn is null && (ClosedAt is null ? Progress.InDivergence > 0 : DivergedAtClosing);

    /// <summary>Whether what was declared to end it has happened, at the closing or at the moment given.</summary>
    /// <param name="now">The moment it is asked, for a campaign still open.</param>
    public bool ReachedStop(DateTimeOffset now)
    {
        if (Declared.StopOn is { } day)
        {
            return DateOnly.FromDateTime((ClosedAt ?? now).UtcDateTime) >= day;
        }

        return LackedAtClosing is { } lacked ? lacked == 0 && !DivergedAtClosing : Progress.Decided == Progress.Items;
    }
}
