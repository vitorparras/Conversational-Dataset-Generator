namespace Core.Persistence.Content.Opinions;

/// <summary>The rule of the opinion, brought by who composes the application: here it is only asked and written down.</summary>
/// <param name="standing">What is recorded of the campaign.</param>
/// <returns>The opinion, in the text it is kept as.</returns>
public delegate string OpinionJudging(CampaignStanding standing);
