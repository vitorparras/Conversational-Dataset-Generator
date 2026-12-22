namespace Core.Persistence.Content.Arbitrating;

/// <summary>A divergence nobody resolved yet, as the queue of who arbitrates tells it: nothing of who read.</summary>
/// <param name="Id">The divergence.</param>
/// <param name="ItemId">The item the two readings are of.</param>
/// <param name="Campaign">The number of the campaign in the domain.</param>
/// <param name="Differs">Where the readings differ, in the codes of the rule that compared them.</param>
/// <param name="OpenedAt">When it was opened.</param>
public sealed record OpenDivergence(long Id, long ItemId, int Campaign, IReadOnlyList<string> Differs, DateTimeOffset OpenedAt);
