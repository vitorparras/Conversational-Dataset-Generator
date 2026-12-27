namespace Core.Ingestion.Contracts.Residue;

/// <summary>A run of letters or of digits of a text, plainly written: lower case, without accent, width or invisible character.</summary>
/// <param name="Start">The code point offset where it starts.</param>
/// <param name="End">The code point offset just past it.</param>
/// <param name="Spaced">Whether a white space, or nothing, comes between it and the one before.</param>
/// <param name="Text">The run, plainly written.</param>
public sealed record ResidueWord(int Start, int End, bool Spaced, string Text)
{
    /// <summary>The place only: the word may be a name.</summary>
    public override string ToString() => $"ResidueWord {{ Start = {Start}, End = {End} }}";
}
