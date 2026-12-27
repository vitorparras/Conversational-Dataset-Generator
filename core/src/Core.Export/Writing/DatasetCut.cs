namespace Core.Export.Writing;

/// <summary>What was asked, and what wrote it.</summary>
public sealed record DatasetCut
{
    public required string CoreVersion { get; init; }

    /// <summary>The version of the steps of the sanitization the core runs now, which the synthetic set is held against.</summary>
    public required string SanitizationVersion { get; init; }

    public required ExportRequest Request { get; init; }

    /// <summary>The conditions the installation knows, the strictest first.</summary>
    public required IReadOnlyList<string> Conditions { get; init; }
    public required ExportFloors Floors { get; init; }

    /// <summary>What the seal of the chain protects, in the words of the installation and without a moment.</summary>
    public required string SealWords { get; init; }
}
