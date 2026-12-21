namespace Core.Persistence.Content.Glossary;

/// <summary>What the curation typed of an entry of the glossary.</summary>
/// <param name="Term">The term.</param>
/// <param name="Meaning">What it means in the material of the domain.</param>
/// <param name="Context">In which context it appears.</param>
/// <param name="Example">A synthetic example of use.</param>
public sealed record GlossaryDraft(string? Term, string? Meaning, string? Context, string? Example)
{
    /// <summary>What the term means in common use, when it means something there too.</summary>
    public string? CommonMeaning { get; init; }

    /// <summary>What tells the two meanings apart.</summary>
    public string? Distinction { get; init; }

    /// <summary>The entry in force this one takes the place of; none for a new term.</summary>
    public long? Replaces { get; init; }

    /// <summary>The doubts the entry answers, which it closes; none for an entry nobody asked for.</summary>
    public IReadOnlyList<long> Answers { get; init; } = [];

    /// <summary>Whether who wrote it was shown what looks like personal data in it and said it is not, which the recording keeps as an event without the text.</summary>
    public bool Confirmed { get; init; }

    /// <summary>Whether the term, its meaning, its context and the example were all given, and the common meaning and the distinction were both given or neither.</summary>
    public bool IsComplete =>
        !string.IsNullOrWhiteSpace(Term) && !string.IsNullOrWhiteSpace(Meaning) && !string.IsNullOrWhiteSpace(Context) && !string.IsNullOrWhiteSpace(Example)
        && string.IsNullOrWhiteSpace(CommonMeaning) == string.IsNullOrWhiteSpace(Distinction);
}
