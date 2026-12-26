namespace Core.Persistence.Content.Glossary;

/// <summary>An entry of the glossary, opened.</summary>
/// <param name="Id">Its identifier, which grows with each entry.</param>
/// <param name="WrittenAt">When it was written.</param>
/// <param name="Term">The term it explains.</param>
/// <param name="Meaning">What the term means in the material of the domain.</param>
/// <param name="Context">In which context it appears.</param>
/// <param name="Example">A synthetic example of use; empty once it is withheld, or when the check found it in the material.</param>
public sealed record GlossaryEntry(long Id, DateTimeOffset WrittenAt, string Term, string Meaning, string Context, string Example)
{
    /// <summary>What the term means in common use; none when the domain gives it its only meaning.</summary>
    public string? CommonMeaning { get; init; }

    /// <summary>What tells the two meanings apart; given whenever the common one is.</summary>
    public string? Distinction { get; init; }

    /// <summary>Whether the example occurs in material that came in after it was written, and then it is not given.</summary>
    public bool ExampleWithheld { get; init; }

    /// <summary>The entry this one took the place of.</summary>
    public GlossaryReference? Replaces { get; init; }

    /// <summary>The entry that took the place of this one, which holds already; none while this one is in force.</summary>
    public GlossaryReference? ReplacedBy { get; init; }

    /// <summary>Whether the entry holds, and how far the check of its example went.</summary>
    public GlossaryEntryCheck Check { get; init; } = new(GlossaryEntryState.Holds, 0, 0, 0);

    /// <summary>Whether an entry written to take the place of this one is being checked, and this one holds until then.</summary>
    public bool ChangeInCheck { get; init; }

    /// <summary>Whether this is what the glossary says of the term now.</summary>
    public bool IsInForce => Check.State == GlossaryEntryState.Holds && ReplacedBy is null;
}
