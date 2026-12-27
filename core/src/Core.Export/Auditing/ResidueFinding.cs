using Core.Ingestion.Contracts.Residue;

namespace Core.Export.Auditing;

/// <summary>A residue in a file, by its place; never what is written there.</summary>
/// <param name="File">The name of the file.</param>
/// <param name="Record">The record of the file.</param>
/// <param name="Part">The text of the record.</param>
/// <param name="Code">The code at the root of the record; null when it has none.</param>
/// <param name="Start">The code point offset where it starts in the text.</param>
/// <param name="End">The code point offset just past it.</param>
/// <param name="Kind">What it is.</param>
/// <param name="Blocks">Whether it stops the export; a suspicion and a released stretch only warn.</param>
public sealed record ResidueFinding(string File, int Record, int Part, string? Code, int Start, int End, ResidueKind Kind, bool Blocks);
