namespace Core.Agreement.Tests;

/// <summary>One number of a case: the measure, over how many items, what was observed, what chance would give and the value.</summary>
internal sealed record KnownValue(string Measure, int Items, Fraction? Observed, Fraction? Chance, Fraction? Value);
