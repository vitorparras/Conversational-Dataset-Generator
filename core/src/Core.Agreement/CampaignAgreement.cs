namespace Core.Agreement;

/// <summary>The observed agreement of a campaign: the total and the partial over the same base, and the principal apart.</summary>
public sealed record CampaignAgreement(AgreementBase Base, ObservedAgreement Total, ObservedAgreement Partial, PrincipalAgreement Principal);
