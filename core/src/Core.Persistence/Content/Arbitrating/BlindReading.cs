namespace Core.Persistence.Content.Arbitrating;

/// <summary>One of the two readings of a divergence, in codes, with nothing that tells whose it is.</summary>
/// <param name="Categories">The categories; none when the person did not decide.</param>
/// <param name="Principal">The principal category; null when the person did not decide.</param>
/// <param name="PrincipalDerived">Whether a tie derived the principal, instead of the person choosing it.</param>
/// <param name="Axes">The value along each dimension, both in codes.</param>
/// <param name="Support">The spans that support it; none when the whole item does or when the person did not decide.</param>
public sealed record BlindReading(
    IReadOnlyList<string> Categories, string? Principal, bool PrincipalDerived, IReadOnlyDictionary<string, string> Axes, IReadOnlyList<BlindSupport> Support)
{
    /// <summary>The code of the reason the person gave for not deciding; null when they decided.</summary>
    public string? UndecidedReason { get; init; }
}
