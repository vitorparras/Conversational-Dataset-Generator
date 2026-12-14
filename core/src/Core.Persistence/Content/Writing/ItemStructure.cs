namespace Core.Persistence.Content.Writing;

/// <summary>
/// Where an item stands in its material, written with it and never changed (issue 126): its position, the position of the message it answers, the moment it was said and the marker of
/// its author, which is the one the pseudonymization drew for that name and never the name.
/// </summary>
/// <param name="Position">The position of the item in its material, from zero, in the order of the moments for a conversation and of the file for any other form.</param>
/// <param name="RepliesTo">The position of the message the item answers; null when it answers none.</param>
/// <param name="SaidAt">The moment the item was said; null when the material gives none.</param>
/// <param name="AuthorMarker">The marker of the author, one the map of the item holds for an author; null when the material declares no author for it.</param>
public sealed record ItemStructure(int Position, int? RepliesTo = null, DateTimeOffset? SaidAt = null, string? AuthorMarker = null);
