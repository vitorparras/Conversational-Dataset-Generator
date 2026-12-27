using Core.Annotation;
using Core.Export;
using Core.Persistence.Content.Exporting;

namespace Core.Host.Releasing;

/// <summary>What the screen of the request shows: the campaign, what would leave of it and what stops it.</summary>
/// <param name="Campaign">The campaign.</param>
/// <param name="Selection">What would leave, and every refusal.</param>
/// <param name="Floors">The limits the domain declares.</param>
public sealed record ReleaseView(ClosedCampaign Campaign, ExportSelection Selection, ExportFloors Floors)
{
    /// <summary>The conditions the installation knows, the strictest first.</summary>
    public required IReadOnlyList<string> Conditions { get; init; }

    /// <summary>When the last opinion on the campaign was given; none when there is none.</summary>
    public DateTimeOffset? OpinionAt { get; init; }

    /// <summary>The taxonomy that names the categories and the reasons; none leaves the codes.</summary>
    public Taxonomy? InForce { get; init; }

    /// <summary>Whether the condition and the limits were measured, which waits for every item to be decided.</summary>
    internal bool IsMeasured => Selection.Digest is not null;

    /// <summary>Whether nothing stops it but what the choices of the form may mend.</summary>
    internal bool CanBeAsked => IsMeasured && Selection.Refusals.All(refusal => refusal.Kind is ExportRefusalKind.ConditionNotCovered or ExportRefusalKind.TooUneven);

    /// <summary>Whether what was typed is whole and nothing stops what it asks.</summary>
    internal bool Takes(ReleaseAsked asked) => IsMeasured && Selection.Refusals.Count == 0 && asked.Campaign == Campaign.Id && asked.IsWhole && Knows(asked.Condition);

    internal ReleaseView In(Taxonomy? inForce) => this with { InForce = inForce };

    internal bool Knows(string condition) => Conditions.Contains(condition, StringComparer.Ordinal);
}
