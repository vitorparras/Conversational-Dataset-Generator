namespace Core.Export.Writing;

/// <summary>What the campaign declared before anyone annotated, without the moments it began and stopped.</summary>
public sealed record DatasetRules
{
    public required string Form { get; init; }
    public int PairPercent { get; init; }
    public int RepeatPercent { get; init; }
    public int RepeatDays { get; init; }
    public int FloorPercent { get; init; }
    public bool CountsCategories { get; init; }
    public bool CountsPrincipal { get; init; }
    public bool CountsAxes { get; init; }
    public int BoundaryTolerance { get; init; }
    public required string Credit { get; init; }
    public required string Distance { get; init; }
    public required string Arbitration { get; init; }
    public bool HasSuggestion { get; init; }
    public required string Stop { get; init; }
}
