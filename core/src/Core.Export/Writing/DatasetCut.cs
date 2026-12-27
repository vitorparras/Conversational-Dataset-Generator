namespace Core.Export.Writing;

/// <summary>What was asked of which domain, and what wrote it.</summary>
public sealed record DatasetCut
{
    public required string Domain { get; init; }
    public required string CoreVersion { get; init; }
    public required ExportRequest Request { get; init; }

    /// <summary>The conditions the installation knows, the strictest first.</summary>
    public required IReadOnlyList<string> Conditions { get; init; }
    public required ExportFloors Floors { get; init; }

    /// <summary>What the seal of the chain protects, in the words of the installation and without a moment.</summary>
    public required string SealWords { get; init; }
}
