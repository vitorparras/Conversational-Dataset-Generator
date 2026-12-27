namespace Core.Ingestion.Contracts.Residue;

/// <summary>Where a residue stands in a text, half-open, in code points; never what is written there.</summary>
/// <param name="Start">The code point offset where it starts.</param>
/// <param name="End">The code point offset just past it.</param>
/// <param name="Kind">What it is.</param>
public sealed record ResidueSpan(int Start, int End, ResidueKind Kind);
