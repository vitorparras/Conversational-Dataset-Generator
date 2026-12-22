namespace Core.Agreement;

/// <summary>An item drawn for a person, with what keeps it from coming back to them.</summary>
/// <param name="Item">The number of the item.</param>
/// <param name="ReadBefore">Whether the person had read it before the campaign.</param>
/// <param name="Replicated">Whether a message of it appears in another item too.</param>
public sealed record DrawnItem(long Item, bool ReadBefore, bool Replicated);
