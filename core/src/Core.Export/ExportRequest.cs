namespace Core.Export;

/// <summary>What is asked to leave: always a whole campaign, under what the contract covers.</summary>
/// <param name="Condition">The strictest condition the contract covers.</param>
/// <param name="LeavesOut">Whether the material stricter than it stays out, instead of refusing the whole.</param>
public sealed record ExportRequest(string Condition, bool LeavesOut);
