namespace Core.Agreement;

/// <summary>Every measure of a campaign over one set of readings, each with its own denominator.</summary>
/// <param name="Observed">The observed agreement on the set of categories and on the principal.</param>
/// <param name="Alpha">The agreement on the set of categories, discounted of chance.</param>
/// <param name="Kappa">The agreement of each pair of people on the principal, discounted of chance.</param>
/// <param name="Dimensions">The agreement along each dimension.</param>
public sealed record MeasuredAgreement(CampaignAgreement Observed, CampaignAlpha Alpha, IReadOnlyList<PairKappa> Kappa, DimensionsAgreement Dimensions);
