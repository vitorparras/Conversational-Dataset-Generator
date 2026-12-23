using Core.Ingestion.Contracts.Measuring;
using Core.Persistence.Content.Measuring;

namespace Core.Persistence.Content.Opinions;

/// <summary>What the agreement and the opinion tell of what is kept of a campaign, brought by who composes the application, so that the rule of each screen is written once.</summary>
/// <param name="kept">The measurements, the last first.</param>
/// <param name="given">The opinions, the last one last.</param>
/// <param name="now">Where the campaign is, which stands for a measurement that did not keep where it was.</param>
/// <param name="limit">The limit of the small slice of the domain.</param>
/// <returns>The screens the next one is weighed with.</returns>
public delegate IReadOnlyList<CampaignScreen> CampaignTelling(IReadOnlyList<Measurement> kept, IReadOnlyList<KeptOpinion> given, ToldCampaign now, int limit);
