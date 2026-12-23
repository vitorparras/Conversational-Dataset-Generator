using Core.Ingestion.Contracts.Measuring;

namespace Core.Persistence.Ingestion;

/// <summary>The campaign of the progress, with the counts it last published: of its items that still have their text, how far their reading went.</summary>
/// <param name="Number">The number of the campaign, counted from the first one of the domain.</param>
/// <param name="Open">Whether the campaign is still open.</param>
/// <param name="PairPercent">The share of the items the campaign declared for more than one person, in percent.</param>
/// <param name="Counts">The counts last published, and which of them are told.</param>
/// <param name="PublishedAt">When they were published.</param>
public sealed record ProgressCampaign(int Number, bool Open, int PairPercent, ToldCampaign Counts, DateTimeOffset PublishedAt);
