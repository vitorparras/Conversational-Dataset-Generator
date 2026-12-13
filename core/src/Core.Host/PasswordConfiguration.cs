using System.Globalization;
using Core.Persistence.People;
using Core.Platform;
using Core.Platform.Configuration;
using ConfigurationSection = Core.Platform.Configuration.ConfigurationSection;

namespace Core.Host;

/// <summary>
/// The work factor of the derivation of passwords: declared by every installation, with no default, since a number chosen here would be the one every installation runs with.
/// A real installation accepts it from <see cref="RealFloor" /> to <see cref="Ceiling" />, both included; a demonstration, which is declared and receives no real material, from
/// <see cref="DemonstrationFloor" /> to the same ceiling. The three numbers live here and nowhere else (decision 0047). The lifetime of a link that resets a password is declared the
/// same way, with no default, and lasts at most <see cref="LinkLifetimeCeiling" />.
/// </summary>
internal static class PasswordConfiguration
{
    internal const string WorkFactorPath = SectionName + ":" + WorkFactorKey;

    internal const string ResetLinkLifetimePath = SectionName + ":" + ResetLinkLifetimeKey;

    /// <summary>The lowest factor of a real installation: the OWASP recommendation for PBKDF2-HMAC-SHA256.</summary>
    internal const int RealFloor = 600_000;

    /// <summary>The lowest factor of a demonstration: any positive number, so that what only exercises the derivation does not pay for it.</summary>
    internal const int DemonstrationFloor = 1;

    /// <summary>The highest factor of any installation: a slower entry would let one request take the server down.</summary>
    internal const int Ceiling = 10_000_000;

    private const string SectionName = "Passwords";
    private const string WorkFactorKey = "WorkFactor";
    private const string ResetLinkLifetimeKey = "ResetLinkLifetime";
    private const string Accepted = "número inteiro de iterações da derivação";
    private const string LinkLifetimeAccepted = "duração maior que zero e de no máximo 1.00:00:00 (dias.horas:minutos:segundos), como 01:00:00";

    /// <summary>The longest a link that resets a password lasts: a day, so that a link forgotten in a mailbox does not stay a way in.</summary>
    internal static readonly TimeSpan LinkLifetimeCeiling = TimeSpan.FromDays(1);

    internal static ConfigurationSection Section { get; } = new(SectionName, [ConfigurationKey.Required(WorkFactorKey), ConfigurationKey.Required(ResetLinkLifetimeKey)]);

    /// <summary>The same section for the migration mode, which derives no password and issues no link: the keys may be given, and are then judged like any other start, but are not required.</summary>
    internal static ConfigurationSection SectionWhenMigrating { get; } = new(SectionName, [ConfigurationKey.Optional(WorkFactorKey), ConfigurationKey.Optional(ResetLinkLifetimeKey)]);

    /// <summary>
    /// The refusals of a work factor declared that is not a whole number inside the interval of the installation, naming the key and the limit that was crossed, and of a lifetime of
    /// the link that is no duration inside its ceiling; none when they are inside, or when they are not declared and the mode does not require them. An installation that did not
    /// declare its kind (the migration mode) is held to the real one.
    /// </summary>
    internal static IReadOnlyList<ConfigurationProblem> Refusals(IReadOnlyDictionary<string, string> values) => [.. FactorRefusals(values), .. LinkLifetimeRefusals(values)];

    /// <summary>The lifetime of a link that resets a password, as the configuration gave it; the configuration has been judged before.</summary>
    internal static TimeSpan ResetLinkLifetime(IReadOnlyDictionary<string, string> values) => SessionConfiguration.Duration(values[ResetLinkLifetimePath])!.Value;

    private static IEnumerable<ConfigurationProblem> LinkLifetimeRefusals(IReadOnlyDictionary<string, string> values) =>
        values.TryGetValue(ResetLinkLifetimePath, out var declared) && (SessionConfiguration.Duration(declared) is not { } lifetime || lifetime > LinkLifetimeCeiling)
            ? [new ConfigurationProblem(ConfigurationProblemKind.ValueNotAccepted, ResetLinkLifetimePath, declared, [LinkLifetimeAccepted])]
            : [];

    private static IReadOnlyList<ConfigurationProblem> FactorRefusals(IReadOnlyDictionary<string, string> values)
    {
        if (!values.TryGetValue(WorkFactorPath, out var declared))
        {
            return [];
        }

        var real = InstallationConfiguration.Of(values).Kind == InstallationKind.Real;
        var floor = real ? RealFloor : DemonstrationFloor;
        var accepted = WorkFactor(declared) switch
        {
            null => $"{Accepted}, de {floor} a {Ceiling}",
            var factor when factor < floor && real => $"{Accepted}, no mínimo {RealFloor} na instalação real",
            var factor when factor < floor => $"{Accepted}, no mínimo {DemonstrationFloor} na instalação de demonstração",
            var factor when factor > Ceiling => $"{Accepted}, no máximo {Ceiling}",
            _ => null,
        };
        return accepted is null ? [] : [new ConfigurationProblem(ConfigurationProblemKind.ValueNotAccepted, WorkFactorPath, declared, [accepted])];
    }

    /// <summary>The refusals of a mode that derives a password: the factor is required there, so a missing one is refused as well as one that is not accepted.</summary>
    internal static IReadOnlyList<ConfigurationProblem> RefusalsWhenRequired(IReadOnlyDictionary<string, string> values)
    {
        if (values.ContainsKey(WorkFactorPath))
        {
            return Refusals(values);
        }

        var missing = new ConfigurationProblem(ConfigurationProblemKind.MissingKey, WorkFactorPath, Found: null, Accepted: null);
        var problems = new ConfigurationProblem[1];
        problems[0] = missing;
        return problems;
    }

    /// <summary>The derivation that runs with the work factor the configuration gave; the configuration has been judged before.</summary>
    internal static PasswordDerivation Derivation(IReadOnlyDictionary<string, string> values) => new(WorkFactor(values[WorkFactorPath])!.Value);

    private static int? WorkFactor(string declared) =>
        int.TryParse(declared, NumberStyles.None, CultureInfo.InvariantCulture, out var factor) ? factor : null;
}
