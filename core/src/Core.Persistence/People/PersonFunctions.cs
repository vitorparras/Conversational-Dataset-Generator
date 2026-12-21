namespace Core.Persistence.People;

/// <summary>The functions a person may hold, as the access policy declares them; the registry takes no other, and the list lives here only.</summary>
public static class PersonFunctions
{
    /// <summary>The function that reads the items of the domain and annotates them.</summary>
    public static string Annotation => "Anotação";

    /// <summary>The function that resolves the divergences between the readings of others.</summary>
    public static string Arbitration => "Arbitragem";

    /// <summary>The function that empties an item of the content: the curation of the collection.</summary>
    public static string Curation => "Curadoria do acervo";

    /// <summary>The function that measures how much who annotates agrees.</summary>
    public static string Evaluation => "Avaliação";

    /// <summary>The function that makes, deactivates and restores the people who operate.</summary>
    public static string Administration => "Administração técnica";

    /// <summary>The function that reads the record of events and of access, and no content.</summary>
    public static string Audit => "Auditoria";

    /// <summary>The six functions of the policy, by the name the policy gives each.</summary>
    public static IReadOnlyList<string> Accepted => [Annotation, Arbitration, Curation, Evaluation, Audit, Administration];

    /// <summary>Whether the name is one of the accepted that work in a domain: all but the administration of the system and the audit, which hold no domain.</summary>
    public static bool HoldsADomain(string? function) =>
        function is not null && IsAccepted(function) && !string.Equals(function, Administration, StringComparison.Ordinal) && !string.Equals(function, Audit, StringComparison.Ordinal);

    /// <summary>Whether the name is one of the accepted, letter by letter.</summary>
    public static bool IsAccepted(string function) => Accepted.Contains(function, StringComparer.Ordinal);
}
