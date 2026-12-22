namespace Core.Persistence.Content.Arbitrating;

/// <summary>What who arbitrates decided of a divergence.</summary>
/// <param name="DomainId">The domain, where the person holds a grant.</param>
/// <param name="PersonId">The person who arbitrates.</param>
/// <param name="DivergenceId">The divergence.</param>
/// <param name="Motive">Why.</param>
public sealed record DivergenceResolution(int DomainId, long PersonId, long DivergenceId, ResolutionMotive Motive)
{
    /// <summary>The reading chosen, whole, by the place it is shown in, one or two; null when the item is undecidable.</summary>
    public int? ChosenReading { get; init; }

    /// <summary>The code of the reason of the version of the campaign, only with <see cref="ResolutionMotive.TaxonomyReason" />.</summary>
    public string? UndecidedReason { get; init; }
}
