namespace Core.Persistence.Content.Drafting;

/// <summary>What a person marked on an item and has not recorded: the identifiers of the taxonomy as the annotation writes them, complete or not, since the core judges only what is recorded.</summary>
public sealed record AnnotationDraft
{
    /// <summary>Whether it was marked for the whole material the item is of, and not for the item.</summary>
    public bool Whole { get; init; }

    /// <summary>Whether the person said it was not possible to decide; what else was marked stays with it.</summary>
    public bool Undecided { get; init; }

    /// <summary>The reason for not deciding; none when none was chosen.</summary>
    public string? Reason { get; init; }

    /// <summary>The categories, one per line; none when none was marked.</summary>
    public string? Categories { get; init; }

    /// <summary>The principal; none when none was chosen, or when the marked ones tie.</summary>
    public string? Principal { get; init; }

    /// <summary>Whether the person said the marked ones tie.</summary>
    public bool PrincipalTied { get; init; }

    /// <summary>The value of each axis chosen, as axis/value, one per line; none when none was chosen.</summary>
    public string? AxisValues { get; init; }

    /// <summary>The spans marked as the support, one per line, as <see cref="AnnotationSupport"/> writes them; none when none was marked.</summary>
    public string? Support { get; init; }

    /// <summary>The last annotation the person had recorded of the target when this was sent, as <see cref="AnnotationDrafts.LastRecordedAsync"/> reads it; none when there was none.</summary>
    public long? After { get; init; }

    /// <summary>When the last change was kept, by the database; none before it is.</summary>
    public DateTimeOffset? SavedAt { get; init; }
}
