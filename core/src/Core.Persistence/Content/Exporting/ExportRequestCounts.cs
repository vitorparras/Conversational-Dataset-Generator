namespace Core.Persistence.Content.Exporting;

/// <summary>What was counted when the export was asked for: codes and numbers, never a text.</summary>
public sealed record ExportRequestCounts
{
    /// <summary>How many items leave.</summary>
    public required int Items { get; init; }

    /// <summary>How many items stay out, by reason.</summary>
    public required IReadOnlyDictionary<string, int> LeftOut { get; init; }

    /// <summary>How many items leave with each category.</summary>
    public required IReadOnlyDictionary<string, int> Categories { get; init; }

    /// <summary>What was measured against each floor, by its name.</summary>
    public required IReadOnlyDictionary<string, decimal> Floors { get; init; }
}
