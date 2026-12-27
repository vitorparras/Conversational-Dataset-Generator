namespace Core.Export.Writing;

/// <summary>An item the campaign drew, whether or not it leaves.</summary>
/// <param name="Code">The code of the item.</param>
/// <param name="ReadBefore">The codes of the people who had read it before the draw.</param>
/// <param name="IsRepeated">Whether another item of the campaign had the same content.</param>
public sealed record DatasetDrawnItem(string Code, IReadOnlyList<string> ReadBefore, bool IsRepeated);
