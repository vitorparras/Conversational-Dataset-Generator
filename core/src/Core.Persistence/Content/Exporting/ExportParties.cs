using Core.Persistence.Content.Reading;

namespace Core.Persistence.Content.Exporting;

/// <summary>Who receives an export and the reference of its contract, opened only after the chain recorded the reading.</summary>
/// <param name="Outcome">What became of the reading.</param>
/// <param name="Recipient">Who receives it, only when it was read.</param>
/// <param name="Contract">The reference of the contract, only when it was read.</param>
public sealed record ExportParties(ContentReadOutcome Outcome, string? Recipient = null, string? Contract = null)
{
    /// <summary>Without the recipient nor the contract, which go to no log.</summary>
    public override string ToString() => $"ExportParties {{ Outcome = {Outcome} }}";
}
