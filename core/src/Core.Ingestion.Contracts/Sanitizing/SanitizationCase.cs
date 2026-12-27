namespace Core.Ingestion.Contracts.Sanitizing;

/// <summary>A text and what the sanitization makes of it, both written by hand.</summary>
/// <param name="Step">The name of the step the case is of, the only one that changes the text.</param>
/// <param name="Raw">The text as it comes in.</param>
/// <param name="Sanitized">The text as it must leave the whole list of steps.</param>
public sealed record SanitizationCase(string Step, string Raw, string Sanitized)
{
    /// <summary>What the language service finds in the text that the step needs; empty when the step needs nothing of it.</summary>
    public IReadOnlyList<CaseOccurrence> Occurrences { get; init; } = [];
}
