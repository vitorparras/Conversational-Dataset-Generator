namespace Core.Persistence.Content.Measuring;

/// <summary>What was declared about a measurement and decides whether another can be put beside it.</summary>
public sealed record MeasurementBase
{
    /// <summary>The domain of the campaign.</summary>
    public required int DomainId { get; init; }

    /// <summary>The campaign measured.</summary>
    public required long CampaignId { get; init; }

    /// <summary>The version of the taxonomy the campaign froze.</summary>
    public required string TaxonomyVersion { get; init; }

    /// <summary>The unit of analysis: the form of the items, by its code.</summary>
    public required string Unit { get; init; }

    /// <summary>Whether every occurrence of the same message counted, instead of one.</summary>
    public required bool EveryReplicated { get; init; }

    /// <summary>The credit of the partial agreement, by its name.</summary>
    public required string Credit { get; init; }

    /// <summary>The distance between the values of a dimension, by its name.</summary>
    public required string Distance { get; init; }

    /// <summary>Whether the campaign showed a suggestion.</summary>
    public required bool Suggestion { get; init; }

    /// <summary>The decimal places the results were rounded to, once.</summary>
    public required int DecimalPlaces { get; init; }
}
