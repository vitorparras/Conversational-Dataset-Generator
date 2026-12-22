namespace Core.Persistence.Content.Measuring;

/// <summary>What one person said of one item of a campaign, in the codes the database keeps, for the arithmetic of the agreement.</summary>
/// <param name="ItemId">The item, or null when the annotation is of the whole material.</param>
/// <param name="Person">The code of the person in the campaign, never who they are.</param>
/// <param name="Provenance">The name of what the annotation did with the suggestion.</param>
public sealed record CampaignReading(long? ItemId, string Person, string Provenance)
{
    /// <summary>The categories; none when undecided.</summary>
    public IReadOnlyList<string> Categories { get; init; } = [];

    /// <summary>The principal category, or null when undecided.</summary>
    public string? Principal { get; init; }

    /// <summary>Whether the tie derived the principal, instead of the person choosing it.</summary>
    public bool PrincipalDerived { get; init; }

    /// <summary>The values along the dimensions, each as the dimension, a slash and the value.</summary>
    public IReadOnlyList<string> AxisValues { get; init; } = [];

    /// <summary>The item where the same message first appears, or null when it is not replicated.</summary>
    public long? FirstOccurrence { get; init; }

    /// <summary>Whether the item had come back to the person, who had read it before in the campaign.</summary>
    public bool SecondPass { get; init; }
}
