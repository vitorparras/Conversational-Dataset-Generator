namespace Core.Ingestion.Contracts.Residue;

/// <summary>A word of a text, plainly written: lower case, without accent, width or invisible character.</summary>
/// <param name="Start">The code point offset where it starts.</param>
/// <param name="End">The code point offset just past it.</param>
/// <param name="Text">The word, plainly written.</param>
public sealed record ResidueWord(int Start, int End, string Text)
{
    /// <summary>The place only: the word may be a name.</summary>
    public override string ToString() => $"ResidueWord {{ Start = {Start}, End = {End} }}";
}
