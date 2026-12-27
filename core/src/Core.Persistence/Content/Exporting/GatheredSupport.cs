namespace Core.Persistence.Content.Exporting;

/// <summary>A span that supports a reading, in code points, by the code of the item it is of.</summary>
public sealed record GatheredSupport(string Item, int Start, int End);
