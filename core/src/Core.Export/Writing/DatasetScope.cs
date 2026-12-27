namespace Core.Export.Writing;

/// <summary>How far of the conversation the person had read.</summary>
/// <param name="First">The code of the first item of what was read.</param>
/// <param name="Last">The code of the last one.</param>
/// <param name="NeighbourRead">Whether what is around the item was read.</param>
/// <param name="ItemsRead">How many items were read.</param>
public sealed record DatasetScope(string? First, string? Last, bool? NeighbourRead, int? ItemsRead);
