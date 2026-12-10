using Core.Persistence.Custody;

namespace Core.Persistence.Domains;

/// <summary>What a grant declares: the last day it is valid, the purpose in words and the reference to the term the person took before the first grant.</summary>
/// <param name="Until">The last day the grant is valid.</param>
/// <param name="Purpose">The purpose in words: not blank, up to 500 characters. It stays in the grant and never reaches the chain.</param>
/// <param name="TermReference">The reference to the term: letters, digits and the signs . _ / -, up to 64 characters, so that no name fits in it.</param>
public sealed record DomainGrantTerms(DateOnly Until, string Purpose, string TermReference)
{
    private const int MaxPurpose = 500;

    /// <summary>
    /// Whether the purpose and the reference hold the shape the table takes. It is stricter than the table where they differ: it counts UTF-16 units, not code points, and any white
    /// space is blank, not only the space; what it refuses never reaches the table.
    /// </summary>
    internal bool Hold => !string.IsNullOrWhiteSpace(Purpose) && Purpose.Length <= MaxPurpose && ProtocolReference.IsValid(TermReference);
}
