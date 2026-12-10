using System.Globalization;
using Core.Platform.Configuration;
using Core.Platform.Sessions;
using ConfigurationSection = Core.Platform.Configuration.ConfigurationSection;

namespace Core.Host;

/// <summary>
/// The two limits of a session, declared by every installation and with no default, since a number chosen here would be the one every installation runs with;
/// each has a ceiling, an hour idle and a day from the entrance (NIST SP 800-63B-4, AAL2).
/// </summary>
internal static class SessionConfiguration
{
    internal const string IdleTimeoutPath = SectionName + ":" + IdleTimeoutKey;

    internal const string AbsoluteTimeoutPath = SectionName + ":" + AbsoluteTimeoutKey;

    /// <summary>The duration every interval of the host is declared in.</summary>
    internal const string Accepted = "duração maior que zero, como 00:30:00 (horas:minutos:segundos) ou 1.00:00:00 (dias.horas:minutos:segundos)";

    internal const string IdleAccepted = "duração maior que zero e de no máximo 01:00:00 (horas:minutos:segundos), como 00:30:00";

    internal const string AbsoluteAccepted = "duração maior que zero e de no máximo 1.00:00:00 (dias.horas:minutos:segundos), como 08:00:00";

    private const string SectionName = "Session";
    private const string IdleTimeoutKey = "IdleTimeout";
    private const string AbsoluteTimeoutKey = "AbsoluteTimeout";

    private static readonly string[] Formats = [@"h\:mm\:ss", @"d\.h\:mm\:ss"];

    private static readonly (string Path, TimeSpan Most, string Accepted)[] Limits =
        [(IdleTimeoutPath, TimeSpan.FromHours(1), IdleAccepted), (AbsoluteTimeoutPath, TimeSpan.FromHours(24), AbsoluteAccepted)];

    internal static ConfigurationSection Section { get; } = new(SectionName, [ConfigurationKey.Required(IdleTimeoutKey), ConfigurationKey.Required(AbsoluteTimeoutKey)]);

    /// <summary>The same section for the migration mode, which opens no session: the limits may be given, but are not required.</summary>
    internal static ConfigurationSection SectionWhenMigrating { get; } = new(SectionName, [ConfigurationKey.Optional(IdleTimeoutKey), ConfigurationKey.Optional(AbsoluteTimeoutKey)]);

    /// <summary>The refusal of each limit declared that is not a duration above zero and within its ceiling; none for one not declared, which the mode requires or not.</summary>
    internal static IReadOnlyList<ConfigurationProblem> Refusals(IReadOnlyDictionary<string, string> values) =>
        [.. Limits
            .Where(limit => values.TryGetValue(limit.Path, out var declared) && (Duration(declared) is not { } duration || duration > limit.Most))
            .Select(limit => new ConfigurationProblem(ConfigurationProblemKind.ValueNotAccepted, limit.Path, values[limit.Path], [limit.Accepted]))];

    /// <summary>The limits the configuration gave; the configuration has been judged before.</summary>
    internal static SessionLifetimes Lifetimes(IReadOnlyDictionary<string, string> values) =>
        new(Duration(values[IdleTimeoutPath])!.Value, Duration(values[AbsoluteTimeoutPath])!.Value);

    internal static TimeSpan? Duration(string declared) =>
        TimeSpan.TryParseExact(declared, Formats, CultureInfo.InvariantCulture, TimeSpanStyles.None, out var duration) && duration > TimeSpan.Zero ? duration : null;
}
