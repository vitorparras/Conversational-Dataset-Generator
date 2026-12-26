namespace Core.Export;

/// <summary>The limits of sufficiency the domain declares; one not declared refuses the export, since there is no default.</summary>
/// <param name="Items">The fewest items that may leave.</param>
/// <param name="PerCategory">The fewest items each category of the version may have.</param>
/// <param name="Ratio">The most times the largest category may be the smallest one.</param>
public sealed record ExportFloors(int? Items, int? PerCategory, int? Ratio);
