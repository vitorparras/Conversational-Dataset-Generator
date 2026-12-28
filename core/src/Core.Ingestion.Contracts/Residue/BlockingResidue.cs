namespace Core.Ingestion.Contracts.Residue;

/// <summary>What the audit stops the files for; any other kind only warns.</summary>
public static class BlockingResidue
{
    /// <summary>The kinds that stop the files.</summary>
    public static IReadOnlyList<ResidueKind> Kinds { get; } = [ResidueKind.Document, ResidueKind.Contact, ResidueKind.MapName];
}
