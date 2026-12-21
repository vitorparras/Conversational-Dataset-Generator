namespace Core.Persistence.Content.Measuring;

/// <summary>The arithmetic of the agreement, brought by who composes the application: here it is only asked and written down.</summary>
/// <param name="campaign">The readings and what was declared about them.</param>
public delegate MeasuredCampaign CampaignMeasuring(CampaignReadings campaign);
