namespace Core.Persistence.Content.Exporting;

/// <summary>A request to export still to be checked, with what makes its set again.</summary>
/// <param name="Id">The request.</param>
/// <param name="Campaign">The campaign.</param>
/// <param name="Condition">The condition the contract covers.</param>
/// <param name="LeavesOut">Whether what is stricter stays out.</param>
/// <param name="Digest">The digest of what was asked for.</param>
public sealed record ExportToCheck(long Id, long Campaign, string Condition, bool LeavesOut, string Digest);
