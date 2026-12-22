namespace Core.Persistence.Content.Glossary;

/// <summary>An entry of the glossary, opened.</summary>
/// <param name="Id">Its identifier, which grows with each entry.</param>
/// <param name="WrittenAt">Since when it holds.</param>
/// <param name="Term">The term it explains.</param>
/// <param name="Meaning">What the term means in the material of the domain.</param>
/// <param name="Context">In which context it appears.</param>
/// <param name="Example">A synthetic example of use; empty once it is withheld.</param>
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

    /// <summary>The entry that took the place of this one; none while it is in force.</summary>
    public GlossaryReference? ReplacedBy { get; init; }
}
