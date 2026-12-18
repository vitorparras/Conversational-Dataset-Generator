namespace Core.Agreement;

/// <summary>What the coefficient is asked over.</summary>
/// <param name="Kind">What is compared.</param>
/// <param name="People">The codes of the people compared.</param>
public sealed record KappaRequest(AgreementKind Kind, IReadOnlyList<string> People);
