namespace Core.Persistence.Content.Exporting;

/// <summary>A request to export as the list shows it, without who receives it.</summary>
/// <param name="Id">The request.</param>
/// <param name="Items">How many items leave.</param>
/// <param name="RequestedAt">When it was asked for.</param>
public sealed record ListedExport(long Id, int Items, DateTimeOffset RequestedAt)
{
    /// <summary>How its check ended; none while it is still to be checked.</summary>
    public ExportCheckOutcome? Check { get; init; }

    /// <summary>What the check found that stops the production: one more than <see cref="ExportChecks.Shown"/> says that there are others.</summary>
    public IReadOnlyList<ListedFinding> Findings { get; init; } = [];
}
