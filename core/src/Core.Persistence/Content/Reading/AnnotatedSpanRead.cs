namespace Core.Persistence.Content.Reading;

/// <summary>The words an annotation of a span points to, or why there are none to give.</summary>
/// <param name="Outcome">What became of the reading.</param>
public sealed record AnnotatedSpanRead(AnnotatedSpanOutcome Outcome)
{
    /// <summary>The words annotated; only when read.</summary>
    public string? Text { get; init; }

    /// <summary>Why the text of the item was not opened; only then.</summary>
    public ContentReadOutcome? Item { get; init; }
}
