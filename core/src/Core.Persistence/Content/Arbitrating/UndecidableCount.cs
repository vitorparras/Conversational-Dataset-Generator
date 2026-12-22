namespace Core.Persistence.Content.Arbitrating;

/// <summary>How many items of a campaign were resolved as undecidable for one reason.</summary>
/// <param name="Campaign">The number of the campaign in the domain.</param>
/// <param name="Reason">The code of the reason of the taxonomy; null when neither reading fits.</param>
/// <param name="Items">How many items.</param>
public sealed record UndecidableCount(int Campaign, string? Reason, int Items);
