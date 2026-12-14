using Core.Persistence.Content.Writing;

namespace Core.Persistence.Content.Reading;

/// <summary>An item of a material as its outline shows it, never a word of it.</summary>
/// <param name="ItemId">The item.</param>
/// <param name="Form">The form of the item: the one it received when accommodated, or else the one its batch declared; null when neither was declared.</param>
/// <param name="Structure">Where the item stands in its material; null for an item written before the structure was recorded.</param>
/// <param name="Emptied">Whether the item was emptied, so that it holds no text to read.</param>
public sealed record MaterialPart(long ItemId, string? Form, ItemStructure? Structure, bool Emptied);
