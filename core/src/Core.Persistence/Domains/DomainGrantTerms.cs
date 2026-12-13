using Core.Persistence.Custody;
using Core.Persistence.People;

namespace Core.Persistence.Domains;

/// <summary>What a grant declares: the last day it is valid, the purpose in words, the reference to the term the person took before the first grant, and the function held in the domain.</summary>
/// <param name="Until">The last day the grant is valid.</param>
/// <param name="Purpose">The purpose in words: not blank, up to 500 characters. It stays in the grant and never reaches the chain.</param>
/// <param name="TermReference">The reference to the term: letters, digits and the signs . _ / -, up to 64 characters, so that no name fits in it.</param>
/// <param name="Function">The function the person holds in the domain: one of those that work in a domain, never the administration of the system nor the audit.</param>
public sealed record DomainGrantTerms(DateOnly Until, string Purpose, string TermReference, string Function)
{
    private const int MaxPurpose = 500;

    /// <summary>
    /// Whether the purpose, the reference and the function hold the shape the table takes. It is stricter than the table where they differ: it counts UTF-16 units, not code points, and any white
    /// space is blank, not only the space; what it refuses never reaches the table.
    /// </summary>
    internal bool Hold => PurposeHolds(Purpose) && TermHolds(TermReference) && PersonFunctions.HoldsADomain(Function);

    /// <summary>Whether a purpose holds the shape the table takes, which a form asks of its field before it grants.</summary>
    public static bool PurposeHolds(string? purpose) => !string.IsNullOrWhiteSpace(purpose) && purpose.Length <= MaxPurpose;

    /// <summary>Whether a reference to the term holds the shape the table takes, which a form asks of its field before it grants.</summary>
    public static bool TermHolds(string? reference) => ProtocolReference.IsValid(reference);
}
