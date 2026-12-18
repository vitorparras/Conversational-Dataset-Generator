namespace Core.Agreement;

/// <summary>The agreement along one dimension, over a base of its own.</summary>
/// <param name="Axis">The dimension and the values it admits.</param>
/// <param name="Observed">The agreement among the items with a value in every reading.</param>
/// <param name="WithoutValue">The items out of that base, for lacking the value in some reading.</param>
public sealed record DimensionAgreement(MeasuredAxis Axis, ObservedAgreement Observed, int WithoutValue);
