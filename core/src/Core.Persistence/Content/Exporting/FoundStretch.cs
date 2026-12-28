using Core.Ingestion.Contracts.Residue;

namespace Core.Persistence.Content.Exporting;

/// <summary>Where the audit found a residue in the files of an export; never what is written there.</summary>
/// <param name="File">The name of the file.</param>
/// <param name="Record">The record of the file, from one.</param>
/// <param name="Part">The text of the record, from zero.</param>
/// <param name="Start">The code point offset where it starts.</param>
/// <param name="End">The code point offset just past it.</param>
/// <param name="Kind">What it is.</param>
public sealed record FoundStretch(string File, int Record, int Part, int Start, int End, ResidueKind Kind)
{
    /// <summary>The code of the item it is of, only when it is of one.</summary>
    public string? Code { get; init; }
}
