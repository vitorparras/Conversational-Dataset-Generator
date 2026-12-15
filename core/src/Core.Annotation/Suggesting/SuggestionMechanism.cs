namespace Core.Annotation.Suggesting;

/// <summary>
/// The mechanism that suggests a label, from the version of the taxonomy alone: it receives no annotation, so that no person's label leaks into what another is shown. Each has
/// a version of its own, which an annotation that took its suggestion records, so that a later mechanism never passes for an earlier one.
/// </summary>
public sealed class SuggestionMechanism
{
    private SuggestionMechanism(string? version) => Version = version;

    /// <summary>No suggestion: every label is created by the person.</summary>
    public static SuggestionMechanism None { get; } = new(null);

    /// <summary>A deliberately poor mechanism, simple and deterministic, that exercises the provenance: the first category of the version, alone and principal.</summary>
    public static SuggestionMechanism Exercise { get; } = new("exercicio-1");

    /// <summary>The version an annotation that took the suggestion records; none when nothing is suggested.</summary>
    public string? Version { get; }

    /// <summary>The suggestion for an item under the version given; none when the mechanism suggests nothing.</summary>
    /// <param name="version">The taxonomy in force for the domain.</param>
    public Suggestion? Suggest(Taxonomy version)
    {
        ArgumentNullException.ThrowIfNull(version);
        return Version is null || version.Categories.Count == 0 ? null : new Suggestion([version.Categories[0].Id], version.Categories[0].Id);
    }
}
