namespace Core.Agreement;

/// <summary>How much the two readings a person made of the same items coincide.</summary>
/// <param name="Person">The code of the person.</param>
/// <param name="NotReturned">The items drawn to come back that the person did not read again.</param>
/// <param name="All">The agreement over every item read twice.</param>
/// <param name="WithoutAccepted">The agreement once the suggestions accepted unchanged are taken out.</param>
public sealed record PersonConsistency(string Person, int NotReturned, CampaignAgreement All, CampaignAgreement WithoutAccepted);
