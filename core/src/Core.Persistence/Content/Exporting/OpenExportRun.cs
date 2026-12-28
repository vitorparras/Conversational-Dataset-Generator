namespace Core.Persistence.Content.Exporting;

/// <summary>A production of an export that has not ended.</summary>
/// <param name="Id">The production.</param>
/// <param name="Request">The request it is of.</param>
public sealed record OpenExportRun(long Id, long Request);
