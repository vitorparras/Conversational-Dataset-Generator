namespace Core.Agreement;

/// <summary>A result of a table, under what names it.</summary>
/// <param name="Codes">The codes of the dimension, of the categories or of the people it is about.</param>
/// <param name="Result">The result.</param>
public sealed record ShownRow(IReadOnlyList<string> Codes, ShownResult Result)
{
    /// <summary>The coefficient of two people beyond chance; none in the other tables, when hidden and when there is none to give.</summary>
    public Fraction? BeyondChance { get; init; }
}
