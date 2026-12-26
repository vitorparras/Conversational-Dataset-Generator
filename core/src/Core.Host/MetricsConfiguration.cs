using System.Collections.Frozen;
using System.Globalization;
using Core.Platform.Configuration;
using ConfigurationSection = Core.Platform.Configuration.ConfigurationSection;

namespace Core.Host;

/// <summary>
/// The limit of the small slice of each domain: below it a count of the domain is too small to show. Declared by every installation that serves, one entry per domain, with no
/// default; the start refuses a domain of the database that has none. And the base from which a result of the agreement is reliable in each domain, which has a default.
/// </summary>
internal static class MetricsConfiguration
{
    internal const string SmallSliceLimitsPath = SectionName + ":" + SmallSliceLimitsKey;

    internal const string Accepted = "pares nome=limite separados por vírgula, um por domínio, sem repetir o nome, com o limite inteiro de 1 em diante";

    internal const string ReliableBasesPath = SectionName + ":" + ReliableBasesKey;

    /// <summary>The items from which a result is reliable, in a domain that declares no other number.</summary>
    internal const int ReliableBase = 30;

    private const string SectionName = "Metrics";
    private const string SmallSliceLimitsKey = "SmallSliceLimits";
    private const string ReliableBasesKey = "ReliableBases";

    internal static ConfigurationSection Section { get; } = new(SectionName, [ConfigurationKey.Required(SmallSliceLimitsKey), ConfigurationKey.Optional(ReliableBasesKey)]);

    /// <summary>The same section for the migration mode, which shows no count: the limits may be given, but are not required.</summary>
    internal static ConfigurationSection SectionWhenMigrating { get; } = new(SectionName, [ConfigurationKey.Optional(SmallSliceLimitsKey), ConfigurationKey.Optional(ReliableBasesKey)]);

    /// <summary>The refusal of limits declared with an entry that is not a name and a whole number from one, or with a name repeated.</summary>
    internal static IReadOnlyList<ConfigurationProblem> Refusals(IReadOnlyDictionary<string, string> values) => Refusals(values, [SmallSliceLimitsPath, ReliableBasesPath]);

    /// <summary>The same refusal, of the keys given.</summary>
    internal static IReadOnlyList<ConfigurationProblem> Refusals(IReadOnlyDictionary<string, string> values, IEnumerable<string> paths) =>
        [
            .. paths.Where(path => values.TryGetValue(path, out var declared) && Parsed(declared) is null)
                .Select(path => new ConfigurationProblem(ConfigurationProblemKind.ValueNotAccepted, path, values[path], [Accepted]))
        ];

    /// <summary>The limit of each domain, by its name; empty when none is declared. The configuration has been judged before.</summary>
    internal static IReadOnlyDictionary<string, int> Limits(IReadOnlyDictionary<string, string> values) =>
        Declared(values, SmallSliceLimitsPath);

    /// <summary>The base from which a result is reliable, by the name of the domain; the domain absent takes <see cref="ReliableBase"/>.</summary>
    internal static IReadOnlyDictionary<string, int> ReliableBases(IReadOnlyDictionary<string, string> values) => Declared(values, ReliableBasesPath);

    /// <summary>The names, among the domains given, that have no limit declared, in the order given.</summary>
    internal static IReadOnlyList<string> Missing(IEnumerable<string> domains, IReadOnlyDictionary<string, int> limits) =>
        [.. domains.Where(name => !limits.ContainsKey(name))];

    /// <summary>The number each domain has in the key, by its name; empty when the key is not declared.</summary>
    internal static FrozenDictionary<string, int> Declared(IReadOnlyDictionary<string, string> values, string path) =>
        values.TryGetValue(path, out var declared) && Parsed(declared) is { } limits ? limits : FrozenDictionary<string, int>.Empty;

    // A name may hold an equals sign, so the limit is what follows the last one.
    private static FrozenDictionary<string, int>? Parsed(string declared)
    {
        var entries = declared.Split(',').Select(entry => (Name: entry[..Math.Max(entry.LastIndexOf('='), 0)].Trim(), Limit: Limit(entry[(entry.LastIndexOf('=') + 1)..]))).ToArray();
        var whole = entries.All(entry => entry.Name.Length > 0 && entry.Limit is not null)
            && entries.Select(entry => entry.Name).Distinct(StringComparer.Ordinal).Count() == entries.Length;
        return whole ? entries.ToFrozenDictionary(entry => entry.Name, entry => entry.Limit!.Value, StringComparer.Ordinal) : null;
    }

    private static int? Limit(string declared) =>
        int.TryParse(declared.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var limit) && limit >= 1 ? limit : null;
}
