namespace Core.Persistence.Content.Exporting;

/// <summary>A finding a production kept, by its place, to be released.</summary>
/// <param name="Id">The finding.</param>
/// <param name="Item">The item it was found in; none when it stands outside them.</param>
/// <param name="Place">Where it is.</param>
/// <param name="IsReleased">Whether it was released.</param>
public sealed record KeptFinding(long Id, long? Item, FoundStretch Place, bool IsReleased);
