namespace Core.Persistence.Content.Exporting;

/// <summary>An item as the draw found it: the codes of who had read it, and whether a message of it was repeated.</summary>
public sealed record GatheredDrawnItem(string Code, IReadOnlyList<string> ReadBefore, bool IsRepeated);
