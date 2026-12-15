namespace Core.Persistence.Content.Assigning;

/// <summary>The counts the state of an item comes from; the state itself is never stored.</summary>
/// <param name="Made">How many people annotated the item.</param>
/// <param name="Missing">How many it is assigned to have not.</param>
public sealed record ItemProgressCounts(int Made, int Missing);
