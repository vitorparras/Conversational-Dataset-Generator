namespace Core.Persistence.Content.Exporting;

/// <summary>What arbitration decided of an item: the code of whose reading was chosen, or none when undecidable, and one motive of the closed list, as it is kept.</summary>
public sealed record GatheredResolution(string Item, string? Chosen, string Motive, string? UndecidedReason);
