using Core.Platform.Configuration;

namespace Core.Annotation.Suggesting;

/// <summary>Which mechanism suggests: none, unless the exercise is chosen by its exact name, since a suggestion left on by omission would bias every label of production.</summary>
public static class SuggestionConfiguration
{
    private const string SectionName = "Suggestion";
    private const string KindKey = "Kind";
    private const string None = "none";
    private const string Exercise = "exercise";

    /// <summary>The section of the mechanism, with no suggestion as the default.</summary>
    public static ConfigurationSection Section => new(SectionName, [ConfigurationKey.WithDefault(KindKey, None).Accepting(Exercise, None)]);

    /// <summary>The mechanism chosen.</summary>
    /// <param name="values">The effective values, already judged.</param>
    public static SuggestionMechanism MechanismOf(IReadOnlyDictionary<string, string> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        return string.Equals(values[SectionName + ":" + KindKey], Exercise, StringComparison.Ordinal) ? SuggestionMechanism.Exercise : SuggestionMechanism.None;
    }
}
