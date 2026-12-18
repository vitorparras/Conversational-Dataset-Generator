namespace Core.Agreement;

/// <summary>The coefficient, or the condition that was not met; never both.</summary>
public sealed record KappaOutcome(PairKappa? Kappa, KappaRefusal? Refusal);
