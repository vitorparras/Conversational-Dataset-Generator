namespace Core.Export;

/// <summary>How many items there are of something named by a code.</summary>
/// <param name="Name">The category, or the reason.</param>
/// <param name="Items">The items.</param>
public sealed record ExportCount(string Name, int Items);
