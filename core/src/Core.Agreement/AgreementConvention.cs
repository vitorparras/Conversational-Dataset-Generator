namespace Core.Agreement;

/// <summary>What whoever recomputes a result needs to know to reach the same number.</summary>
public sealed record AgreementConvention(AgreementKind Kind, CreditFunction Function, ItemCredit ItemCredit);
