using Core.Ingestion.Contracts.Measuring;

namespace Core.Persistence.Content.Measuring;

/// <summary>What the agreement tells of the measurements kept of a campaign, brought by who composes the application, so that the rule of its screen is written once.</summary>
/// <param name="kept">The measurements, the last first.</param>
/// <param name="now">Where the campaign is, which stands for a measurement that did not keep where it was.</param>
/// <param name="limit">The limit of the small slice of the domain.</param>
/// <returns>The screen of each measurement told, the first measured first.</returns>
public delegate IReadOnlyList<CampaignScreen> MeasurementsTelling(IReadOnlyList<Measurement> kept, ToldCampaign now, int limit);
