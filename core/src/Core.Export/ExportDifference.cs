namespace Core.Export;

/// <summary>A count that is not the one asked for, told without the code of any item.</summary>
/// <param name="Name">What was counted: a constant of <see cref="ExportComparison" />, a reason or a category.</param>
/// <param name="Asked">How many were asked for.</param>
/// <param name="Found">How many there are now.</param>
public sealed record ExportDifference(string Name, int Asked, int Found);
