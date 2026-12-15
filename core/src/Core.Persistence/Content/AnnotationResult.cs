using Core.Persistence.Custody;

namespace Core.Persistence.Content;

/// <summary>What became of an annotation, the row written and why the chain refused it.</summary>
/// <param name="Outcome">What became of the annotation.</param>
public sealed record AnnotationResult(AnnotationOutcome Outcome)
{
    /// <summary>The annotation written.</summary>
    public long? Id { get; init; }

    /// <summary>Why the chain did not record the annotation.</summary>
    public CustodyResult? Refusal { get; init; }
}
