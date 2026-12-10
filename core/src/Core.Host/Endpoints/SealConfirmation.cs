namespace Core.Host.Endpoints;

/// <summary>The end of the record of a seal the person kept: the way it ended and, when it was refused, the reason in words.</summary>
/// <param name="Outcome">How the record ended.</param>
/// <param name="Reason">The reason in words, for whoever operates; empty when there is none to tell.</param>
internal sealed record SealConfirmation(SealConfirmationOutcome Outcome, string Reason)
{
    internal static SealConfirmation Done { get; } = new(SealConfirmationOutcome.Recorded, string.Empty);

    internal static SealConfirmation Refused(SealConfirmationOutcome outcome, string reason) => new(outcome, reason);
}
