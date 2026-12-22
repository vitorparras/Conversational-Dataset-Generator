namespace Core.Persistence.Content.Measuring;

/// <summary>A campaign as the measurements name it, with what it declared that decides whether its numbers can be put beside those of another.</summary>
/// <param name="Id">The campaign.</param>
/// <param name="Number">Its place among the campaigns of the domain, from one.</param>
public sealed record NumberedCampaign(long Id, int Number)
{
    /// <summary>The domain of the campaign.</summary>
    public required int DomainId { get; init; }

    /// <summary>The version of the taxonomy it froze.</summary>
    public required string TaxonomyVersion { get; init; }

    /// <summary>The form of its items, by its code.</summary>
    public required string Unit { get; init; }

    /// <summary>The credit of the partial agreement, by its name.</summary>
    public required string Credit { get; init; }

    /// <summary>The distance between the values of a dimension, by its name.</summary>
    public required string Distance { get; init; }

    /// <summary>Whether it showed a suggestion.</summary>
    public required bool Suggestion { get; init; }

    /// <summary>What it declared, as a measurement of it counted and rounded in the way given would.</summary>
    /// <param name="like">The measurement whose way is taken.</param>
    public MeasurementBase MeasuredLike(MeasurementBase like)
    {
        ArgumentNullException.ThrowIfNull(like);
        return like with { DomainId = DomainId, CampaignId = Id, TaxonomyVersion = TaxonomyVersion, Unit = Unit, Credit = Credit, Distance = Distance, Suggestion = Suggestion };
    }
}
