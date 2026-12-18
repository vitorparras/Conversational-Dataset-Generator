namespace Core.Agreement;

/// <summary>The agreement on the principal category, over a base of its own.</summary>
/// <param name="Observed">The agreement among principals of the same origin, both chosen or both derived from a tie.</param>
/// <param name="Tied">The items of that base with a principal the tie derived.</param>
/// <param name="ChosenAgainstTied">The items out of that base, for only having a chosen principal against a derived one.</param>
public sealed record PrincipalAgreement(ObservedAgreement Observed, int Tied, int ChosenAgainstTied);
