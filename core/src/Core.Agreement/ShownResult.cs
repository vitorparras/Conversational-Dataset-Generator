namespace Core.Agreement;

/// <summary>A result as the screen may tell it: the value never goes without its base, and both are hidden together.</summary>
/// <param name="Value">The value; none when hidden or when there was nothing to compare.</param>
/// <param name="Items">The items it was measured over; none when hidden.</param>
/// <param name="Concealment">Why it is hidden.</param>
public sealed record ShownResult(Fraction? Value, int? Items, Concealment Concealment);
