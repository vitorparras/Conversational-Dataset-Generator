namespace Core.Persistence.Content.Glossary;

/// <summary>What became of an entry of the glossary sent to be recorded.</summary>
public enum GlossaryOutcome
{
    /// <summary>The entry was recorded and is in force.</summary>
    Recorded,

    /// <summary>The person has the same entry in force already, and nothing was written.</summary>
    AlreadyRecorded,

    /// <summary>The term, its meaning, its context or the example is missing, or one of the common meaning and the distinction came without the other, and nothing was written.</summary>
    Incomplete,

    /// <summary>The person does not curate the domain, and nothing was written.</summary>
    NotCuration,

    /// <summary>The entry to be replaced is not in force in the domain, and nothing was written.</summary>
    NotInForce,

    /// <summary>A doubt the entry answers is not open any more, and nothing was written: the entry and the end of its doubts are recorded together or not at all.</summary>
    DoubtNotOpen,

    /// <summary>The example occurs, whole, in the material of the domain, and nothing was written.</summary>
    ExampleInTheMaterial,

    /// <summary>The example was not found, but a text of the material could not be opened to look for it, and nothing was written.</summary>
    MaterialNotOpened,
}
