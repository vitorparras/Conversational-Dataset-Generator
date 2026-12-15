using Core.Platform.Configuration;
using ConfigurationSection = Core.Platform.Configuration.ConfigurationSection;

namespace Core.Host;

/// <summary>
/// How long the draft of an annotation lasts after its last change, declared by every installation that serves and with no default, since a term chosen here would be one the
/// installation never agreed to; at most <see cref="Ceiling" />, so that a draft forgotten does not stay for good.
/// </summary>
internal static class DraftConfiguration
{
    internal const string LifetimePath = SectionName + ":" + LifetimeKey;

    internal static readonly TimeSpan Ceiling = TimeSpan.FromDays(30);

    private const string SectionName = "Annotation";
    private const string LifetimeKey = "DraftLifetime";
    private const string Accepted = "duração maior que zero e de no máximo 30.00:00:00 (dias.horas:minutos:segundos), como 7.00:00:00";

    internal static ConfigurationSection Section { get; } = new(SectionName, [ConfigurationKey.Required(LifetimeKey)]);

    /// <summary>The same section for the migration mode, which keeps no draft: the term may be given, and is then judged, but is not required.</summary>
    internal static ConfigurationSection SectionWhenMigrating { get; } = new(SectionName, [ConfigurationKey.Optional(LifetimeKey)]);

    /// <summary>The refusal of a term declared that is not a duration above zero and within the ceiling; none when it is, or when none was declared.</summary>
    internal static IReadOnlyList<ConfigurationProblem> Refusals(IReadOnlyDictionary<string, string> values) =>
        values.TryGetValue(LifetimePath, out var declared) && (SessionConfiguration.Duration(declared) is not { } lifetime || lifetime > Ceiling)
            ? [new ConfigurationProblem(ConfigurationProblemKind.ValueNotAccepted, LifetimePath, declared, [Accepted])]
            : [];

    /// <summary>The term the configuration gave; the configuration has been judged before.</summary>
    internal static TimeSpan Lifetime(IReadOnlyDictionary<string, string> values) => SessionConfiguration.Duration(values[LifetimePath])!.Value;
}
