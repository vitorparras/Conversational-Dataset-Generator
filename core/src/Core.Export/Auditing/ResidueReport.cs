namespace Core.Export.Auditing;

/// <summary>What the audit says of the files.</summary>
/// <param name="Findings">The findings, in the order of the files.</param>
/// <param name="Unchecked">The records the names of the own conversation were not looked for in; a conversation with no name comes with an empty list, and is not here.</param>
/// <param name="Unanswered">How many texts the language service gave no answer for, and so hold names nobody suspected.</param>
public sealed record ResidueReport(IReadOnlyList<ResidueFinding> Findings, IReadOnlyList<UncheckedRecord> Unchecked, int Unanswered)
{
    /// <summary>Whether the files may not leave: a finding stops them, or a record that was not checked.</summary>
    public bool Blocks => Unchecked.Count > 0 || Findings.Any(finding => finding.Blocks);
}
