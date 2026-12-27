namespace Core.Export.Writing;

/// <summary>What the arbitration of an item came to, beside the readings it was about.</summary>
/// <param name="Item">The code of the item.</param>
/// <param name="Chosen">The code of the person whose reading was chosen; none when the item could not be decided.</param>
/// <param name="Motive">The motive, of the closed list.</param>
/// <param name="UndecidedReason">The reason of the taxonomy, when the motive is one.</param>
public sealed record DatasetResolution(string Item, string? Chosen, string Motive, string? UndecidedReason);
