namespace Core.Persistence.Content.Exporting;

/// <summary>A campaign as it was declared and drawn; every value of a closed list is as it is kept.</summary>
public sealed record GatheredCampaign
{
    public required string Form { get; init; }
    public required int PairPercent { get; init; }
    public required int RepeatPercent { get; init; }
    public required int RepeatDays { get; init; }
    public required int FloorPercent { get; init; }
    public required bool CountsCategories { get; init; }
    public required bool CountsPrincipal { get; init; }
    public required bool CountsAxes { get; init; }
    public required int BoundaryTolerance { get; init; }
    public required string Credit { get; init; }
    public required string Distance { get; init; }
    public required string Arbitration { get; init; }
    public required bool HasSuggestion { get; init; }
    public required string Stop { get; init; }

    /// <summary>The seed it was opened with.</summary>
    public required string Seed { get; init; }

    /// <summary>Whether the draw named the items by their codes.</summary>
    public required bool IsDrawnByCode { get; init; }

    /// <summary>The whole text of its version of the taxonomy, with the examples that must not leave.</summary>
    public required string Taxonomy { get; init; }

    /// <summary>The seeds of the shares drawn again, in the order they were drawn.</summary>
    public IReadOnlyList<string> LaterSeeds { get; init; } = [];

    /// <summary>Who annotates in it.</summary>
    public IReadOnlyList<GatheredPerson> People { get; init; } = [];

    /// <summary>Every item drawn, the ones that stay out included.</summary>
    public IReadOnlyList<GatheredDrawnItem> Drawn { get; init; } = [];

    /// <summary>The categories of the version whose examples must not leave.</summary>
    public IReadOnlyList<string> Withheld { get; init; } = [];
}
