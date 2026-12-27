namespace Core.Export.Auditing;

/// <summary>What the audit says of the files.</summary>
/// <param name="Findings">The findings, in the order of the files.</param>
/// <param name="Unanswered">How many texts the language service gave no answer for, and so hold names nobody suspected.</param>
public sealed record ResidueReport(IReadOnlyList<ResidueFinding> Findings, int Unanswered);
