namespace Core.Persistence.Content.Exporting;

/// <summary>A request to export as the list shows it, without who receives it.</summary>
/// <param name="Id">The request.</param>
/// <param name="Items">How many items leave.</param>
/// <param name="RequestedAt">When it was asked for.</param>
public sealed record ListedExport(long Id, int Items, DateTimeOffset RequestedAt);
