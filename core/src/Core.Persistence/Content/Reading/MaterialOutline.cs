namespace Core.Persistence.Content.Reading;

/// <summary>The outline of the material an item belongs to: its accepted batch and every item of it, by position and then by entrance, without a word of any.</summary>
/// <param name="BatchId">The batch the material came in with.</param>
/// <param name="Parts">The items of the material.</param>
public sealed record MaterialOutline(long BatchId, IReadOnlyList<MaterialPart> Parts);
