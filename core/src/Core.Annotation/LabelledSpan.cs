namespace Core.Annotation;

/// <summary>A span who annotates sends, with the label of its own: its limits as the browser selected them, and the categories, the principal or the tie, and one value per axis.</summary>
/// <param name="Start">The index where the span begins.</param>
/// <param name="End">The index just after its last character.</param>
public sealed record LabelledSpan(int Start, int End)
{
    /// <summary>The categories, in any order: the version gives the order they are written in.</summary>
    public IReadOnlyList<string> Categories { get; init; } = [];

    /// <summary>The principal, one of the categories; more than one, or one with the tie, is a defect.</summary>
    public IReadOnlyList<string> Principals { get; init; } = [];

    /// <summary>Whether who annotates declares a tie among the categories, which derives the principal from the order of the version.</summary>
    public bool Tie { get; init; }

    /// <summary>The value of each axis, by the axis.</summary>
    public IReadOnlyDictionary<string, string> Axes { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);
}
