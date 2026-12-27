namespace Core.Export.Writing;

/// <summary>An item the campaign drew, whether or not it leaves.</summary>
/// <param name="Code">The code of the item.</param>
/// <param name="ReadBefore">The codes of the people who had read it before the draw.</param>
/// <param name="IsRepeated">Whether, when the campaign opened, a message of the item was repeated in the material of the domain.</param>
public sealed record DatasetDrawnItem(string Code, IReadOnlyList<string> ReadBefore, bool IsRepeated);
