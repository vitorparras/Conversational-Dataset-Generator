namespace Core.Persistence.Ingestion;

/// <summary>The campaign of the progress, with the counts it last published: of its items that still have their text, how far their reading went.</summary>
/// <param name="Number">The number of the campaign, counted from the first one of the domain.</param>
/// <param name="Open">Whether the campaign is still open.</param>
/// <param name="PairPercent">The share of the items the campaign declared for more than one person, in percent.</param>
/// <param name="Decided">How many items everyone read, with no divergence left.</param>
/// <param name="Waiting">How many items someone read and someone did not yet.</param>
/// <param name="Twice">How many items more than one person read.</param>
/// <param name="Items">How many items the campaign has.</param>
/// <param name="Measured">How many items each measurement kept of the campaign measured, in each way of counting the replicated messages, as the agreement screen may show them; none before the first.</param>
public sealed record ProgressCampaign(int Number, bool Open, int PairPercent, long Decided, long Waiting, long Twice, long Items, IReadOnlyList<long>? Measured = null);
