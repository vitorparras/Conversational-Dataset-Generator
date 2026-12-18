namespace Core.Agreement;

/// <summary>The agreement along each dimension, never added up between them nor with the categories.</summary>
/// <param name="Base">The items measured and the ones left out.</param>
/// <param name="Axes">One result per dimension, in the order the domain declares them.</param>
public sealed record DimensionsAgreement(AgreementBase Base, IReadOnlyList<DimensionAgreement> Axes)
{
    /// <summary>Whether the domain has dimensions; without them there is no agreement to tell, which is not an agreement of zero.</summary>
    public bool HasAxes => Axes.Count > 0;
}
