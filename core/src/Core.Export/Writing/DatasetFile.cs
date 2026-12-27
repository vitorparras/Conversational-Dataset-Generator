namespace Core.Export.Writing;

/// <summary>One file of the set.</summary>
public sealed record DatasetFile(string Name, ReadOnlyMemory<byte> Content);
