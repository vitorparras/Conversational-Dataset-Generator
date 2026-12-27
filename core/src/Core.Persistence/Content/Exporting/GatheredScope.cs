namespace Core.Persistence.Content.Exporting;

/// <summary>The block a reading was made in, by the codes of its first and its last item, and how much was read; only the count for a reading of a whole material.</summary>
public sealed record GatheredScope(string? First, string? Last, bool? NeighbourRead, int? ItemsRead);
