namespace Core.Agreement;

/// <summary>What the progress tells of a campaign at a moment, of its items that still have their text.</summary>
/// <param name="Decided">The items everyone read, with no divergence left.</param>
/// <param name="Waiting">The items waiting another reading.</param>
/// <param name="Items">All of them.</param>
public sealed record ToldProgress(long Decided, long Waiting, long Items);
