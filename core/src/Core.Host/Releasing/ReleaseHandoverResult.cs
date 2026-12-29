namespace Core.Host.Releasing;

/// <summary>What came of handing an export over.</summary>
/// <param name="Outcome">How it ended.</param>
/// <param name="Archive">The file, only when the delivery was recorded.</param>
internal sealed record ReleaseHandoverResult(ReleaseHandoverOutcome Outcome, byte[]? Archive = null);
