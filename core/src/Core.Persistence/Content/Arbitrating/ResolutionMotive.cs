namespace Core.Persistence.Content.Arbitrating;

/// <summary>Why a divergence was resolved as it was: the first four with a reading chosen, the last two with none.</summary>
public enum ResolutionMotive
{
    /// <summary>The other reading does not fit the definition.</summary>
    OtherDoesNotFit,

    /// <summary>The definition is ambiguous.</summary>
    DefinitionAmbiguous,

    /// <summary>The other reading lacked context.</summary>
    OtherLackedContext,

    /// <summary>Another motive.</summary>
    Other,

    /// <summary>The item is undecidable because neither of the two readings fits.</summary>
    NeitherFits,

    /// <summary>The item is undecidable for a reason of the version of the taxonomy, which goes with it.</summary>
    TaxonomyReason,
}
