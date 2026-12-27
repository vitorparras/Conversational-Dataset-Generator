namespace Core.Persistence.Content.Exporting;

/// <summary>How the check of a request ended.</summary>
/// <param name="Outcome">The end.</param>
public sealed record ExportCheck(ExportCheckOutcome Outcome)
{
    /// <summary>What stops the production, which only <see cref="ExportCheckOutcome.Blocked"/> has.</summary>
    public IReadOnlyList<ExportFinding> Findings { get; init; } = [];
}
