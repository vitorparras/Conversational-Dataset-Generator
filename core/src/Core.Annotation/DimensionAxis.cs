namespace Core.Annotation;

/// <summary>One axis of the dimensions and the closed values it accepts; an annotation gives it exactly one of them.</summary>
/// <param name="Id">The identifier of the axis.</param>
/// <param name="Label">The label the screen shows.</param>
/// <param name="Values">The values, never empty.</param>
public sealed record DimensionAxis(string Id, string Label, IReadOnlyList<TaxonomyOption> Values);
