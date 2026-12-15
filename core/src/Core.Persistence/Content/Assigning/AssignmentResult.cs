using Core.Persistence.Custody;

namespace Core.Persistence.Content.Assigning;

/// <summary>What became of an assignment or of its removal, and why the chain refused it.</summary>
/// <param name="Outcome">What became of it.</param>
public sealed record AssignmentResult(AssignmentOutcome Outcome)
{
    /// <summary>Why the chain did not record the event.</summary>
    public CustodyResult? Refusal { get; init; }
}
