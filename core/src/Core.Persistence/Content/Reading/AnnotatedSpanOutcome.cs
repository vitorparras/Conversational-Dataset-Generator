namespace Core.Persistence.Content.Reading;

/// <summary>What became of the words an annotation of a span points to.</summary>
public enum AnnotatedSpanOutcome
{
    /// <summary>Read: the words are the ones annotated.</summary>
    Read = 0,

    /// <summary>The person reaches no annotation of a span of that identifier in the domain.</summary>
    NotFound = 1,

    /// <summary>The text of the item changed or was emptied after the annotation, so the limits no longer say which words they were.</summary>
    Stale = 2,

    /// <summary>The text of the item was not opened; the reading of the item says why.</summary>
    NotOpened = 3,
}
