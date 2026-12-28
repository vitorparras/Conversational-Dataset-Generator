namespace Core.Persistence.Content.Exporting;

/// <summary>How a production of an export stands: still open, ready or stopped at a check.</summary>
/// <param name="Id">The production.</param>
/// <param name="EndedAt">When it ended; none while it is open.</param>
/// <param name="StoppedAt">The check that stopped it, only when one did.</param>
/// <param name="Content">The digest of its content, only when it is ready.</param>
/// <param name="Seal">How many events the seal accepted counts, only when it ended with one.</param>
public sealed record ExportRunStanding(long Id, DateTimeOffset? EndedAt, ExportRunCheck? StoppedAt, string? Content, long? Seal);
