using Core.Ingestion.Contracts.Residue;

namespace Core.Persistence.Content.Exporting;

/// <summary>What the check of a request found; never where in the text, nor what is written there.</summary>
/// <param name="Code">The code of the item; none when it is in no item.</param>
/// <param name="Kind">What it is.</param>
public sealed record ExportFinding(string? Code, ResidueKind Kind);
