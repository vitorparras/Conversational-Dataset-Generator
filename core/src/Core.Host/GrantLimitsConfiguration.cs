using System.Globalization;
using Core.Platform.Configuration;
using ConfigurationSection = Core.Platform.Configuration.ConfigurationSection;

namespace Core.Host;

/// <summary>
/// The limits of a grant through the screen (#601), declared by every installation that serves and with no default (P6), since a term chosen here would be one the installation never
/// agreed to: the longest term, in days from today, and how many days before its end a grant is marked as ending soon.
/// </summary>
internal static class GrantLimitsConfiguration
{
    internal const string MaximumDaysPath = SectionName + ":" + MaximumDaysKey;
    internal const string NoticeLeadPath = SectionName + ":" + NoticeLeadKey;
    private const string SectionName = "Access";
    private const string MaximumDaysKey = "GrantMaximumDays";
    private const string NoticeLeadKey = "GrantNoticeLead";
    private const string Accepted = "número inteiro de dias de 1 a 3650, como 90";
    private const int LongestDays = 3650;

    internal static ConfigurationSection Section { get; } = new(SectionName, new[] { ConfigurationKey.Required(MaximumDaysKey), ConfigurationKey.Required(NoticeLeadKey) }.AsReadOnly());

    /// <summary>The same section for the migration mode, which grants nothing: the limits may be given, and are then judged, but are not required.</summary>
    internal static ConfigurationSection SectionWhenMigrating { get; } =
        new(SectionName, new[] { ConfigurationKey.Optional(MaximumDaysKey), ConfigurationKey.Optional(NoticeLeadKey) }.AsReadOnly());

    /// <summary>The refusal of each limit declared that is not a whole number of days in the range; none for what was not declared.</summary>
    internal static IReadOnlyList<ConfigurationProblem> Refusals(IReadOnlyDictionary<string, string> values) =>
        new[] { MaximumDaysPath, NoticeLeadPath }
            .Where(path => values.TryGetValue(path, out var declared) && Days(declared) is null)
            .Select(path => new ConfigurationProblem(ConfigurationProblemKind.ValueNotAccepted, path, values[path], new[] { Accepted }.AsReadOnly()))
            .ToList()
            .AsReadOnly();

    /// <summary>The limits the configuration gave; the configuration has been judged before.</summary>
    internal static GrantLimits Of(IReadOnlyDictionary<string, string> values) => new(Days(values[MaximumDaysPath])!.Value, Days(values[NoticeLeadPath])!.Value);

    private static int? Days(string declared) =>
        int.TryParse(declared, NumberStyles.None, CultureInfo.InvariantCulture, out var days) && days is >= 1 and <= LongestDays ? days : null;
}

/// <summary>The limits of a grant through the screen.</summary>
/// <param name="MaximumDays">The longest term, in days from today: the last day granted is at most today plus these.</param>
/// <param name="NoticeLeadDays">How many days before its end a grant in force is marked as ending soon.</param>
internal sealed record GrantLimits(int MaximumDays, int NoticeLeadDays);
