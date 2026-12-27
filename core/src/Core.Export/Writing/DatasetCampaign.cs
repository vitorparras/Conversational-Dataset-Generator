namespace Core.Export.Writing;

/// <summary>The campaign as it was declared and drawn.</summary>
public sealed record DatasetCampaign
{
    public required DatasetRules Rules { get; init; }

    /// <summary>The seed the campaign was opened with, which also names it outside.</summary>
    public required string Seed { get; init; }

    /// <summary>The seeds of the shares drawn again after somebody left, in the order they were drawn.</summary>
    public IReadOnlyList<string> LaterSeeds { get; init; } = [];

    /// <summary>Whether the draw named the items by their codes, and not by a number that never leaves.</summary>
    public bool IsDrawnByCode { get; init; }
    public required IReadOnlyList<DatasetPerson> People { get; init; }

    /// <summary>Everything that was drawn; the writer keeps out the code of what is in no file.</summary>
    public required IReadOnlyList<DatasetDrawnItem> Drawn { get; init; }
}
