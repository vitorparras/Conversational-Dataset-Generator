namespace Core.Export.Writing;

/// <summary>A passage a reading rests on, in code points of the text that leaves.</summary>
public sealed record DatasetSupport(string Item, int Start, int End);
