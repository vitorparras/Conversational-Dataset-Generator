using System.Globalization;
using Core.Platform;
using Core.Platform.Configuration;
using ConfigurationSection = Core.Platform.Configuration.ConfigurationSection;

namespace Core.Host;

/// <summary>
/// What a real installation declares about its safekeeping copy: when the recovery was last tested and who holds the copy.
/// The system cannot check either, so it asks for the declaration and writes it down.
/// </summary>
internal static class SafekeepingConfiguration
{
    internal const string LastRecoveryTestPath = SectionName + ":" + LastRecoveryTestKey;

    internal const string HolderPath = SectionName + ":" + HolderKey;

    private const string SectionName = "Custody";
    private const string LastRecoveryTestKey = "LastRecoveryTest";
    private const string HolderKey = "Holder";
    private const string DateFormat = "yyyy-MM-dd";
    private const string OwnValue = "um valor próprio, não um de exemplo";

    /// <summary>The values the .env.example writes and the holder the installation guide (docs/operacao/024) writes, which a real installation must replace with its own.</summary>
    private static readonly KeyValuePair<string, string>[] ExampleValues =
        [KeyValuePair.Create(LastRecoveryTestPath, "2026-01-01"), KeyValuePair.Create(HolderPath, "PESSOA_1"), KeyValuePair.Create(HolderPath, "QUEM_DETEM")];

    /// <summary>Both keys are optional to the schema, which does not know the kind; a demonstration needs neither, and a real installation is held to them by <see cref="Refusals"/>.</summary>
    internal static ConfigurationSection Section { get; } =
        new(SectionName, [ConfigurationKey.Optional(LastRecoveryTestKey), ConfigurationKey.Optional(HolderKey).AsSensitive()]);

    /// <summary>
    /// What a real installation lacks in its declaration, or still writes as an example in any case and with spaces at the ends, naming every key at fault once; a demonstration lacks
    /// nothing.
    /// </summary>
    internal static IReadOnlyList<ConfigurationProblem> Refusals(IReadOnlyDictionary<string, string> values, InstallationKind kind)
    {
        if (kind != InstallationKind.Real)
        {
            return [];
        }

        ConfigurationProblem[] problems =
        [
            .. new[] { LastRecoveryTestPath, HolderPath }
                .Where(path => !values.ContainsKey(path))
                .Select(path => new ConfigurationProblem(ConfigurationProblemKind.MissingKey, path, Found: null, Accepted: null)),
            .. values.TryGetValue(LastRecoveryTestPath, out var date) && !IsIsoDate(date)
                ? [new ConfigurationProblem(ConfigurationProblemKind.ValueNotAccepted, LastRecoveryTestPath, date, [$"uma data ISO, {DateFormat}"])]
                : Array.Empty<ConfigurationProblem>(),
            // The holder is a sensitive key, so its refusal does not echo it.
            .. ExampleValues
                .Where(example => values.TryGetValue(example.Key, out var value) && string.Equals(value.Trim(), example.Value, StringComparison.OrdinalIgnoreCase))
                .Select(example => new ConfigurationProblem(
                    ConfigurationProblemKind.ValueNotAccepted, example.Key, string.Equals(example.Key, HolderPath, StringComparison.Ordinal) ? null : example.Value, [OwnValue])),
        ];

        // A date that is not ISO is refused as such, and not again as the example it holds between spaces.
        return [.. problems.DistinctBy(problem => problem.Key, StringComparer.Ordinal)];
    }

    /// <summary>What the installation declared, once both keys are; null when it did not declare them.</summary>
    internal static SafekeepingDeclaration? Declaration(IReadOnlyDictionary<string, string> values) =>
        values.TryGetValue(LastRecoveryTestPath, out var date) && values.TryGetValue(HolderPath, out var holder)
            ? new SafekeepingDeclaration(date, holder)
            : null;

    private static bool IsIsoDate(string text) =>
        DateOnly.TryParseExact(text, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
}
