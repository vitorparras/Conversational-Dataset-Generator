namespace Core.Agreement;

/// <summary>A dimension the domain declares, in codes.</summary>
/// <param name="Axis">The code of the dimension.</param>
/// <param name="Values">The values it admits.</param>
public sealed record MeasuredAxis(string Axis, IReadOnlyList<string> Values);
