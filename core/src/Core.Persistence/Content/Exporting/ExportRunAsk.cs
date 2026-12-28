namespace Core.Persistence.Content.Exporting;

/// <summary>What became of sending an export to be produced.</summary>
/// <param name="Outcome">What became of it.</param>
/// <param name="Run">The production, only when it was asked for.</param>
public sealed record ExportRunAsk(ExportRunAskOutcome Outcome, long? Run = null);
