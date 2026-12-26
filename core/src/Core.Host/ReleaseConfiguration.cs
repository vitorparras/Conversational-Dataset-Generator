using Core.Export;
using Core.Platform.Configuration;
using ConfigurationSection = Core.Platform.Configuration.ConfigurationSection;

namespace Core.Host;

/// <summary>
/// The limits of sufficiency of each domain, below which nothing of it leaves: the fewest items, the fewest of each category and how many times the largest category may be the smallest. None has a
/// default and none is required at the start: a domain without them is refused when something of it is asked to leave.
/// </summary>
internal static class ReleaseConfiguration
{
    internal const string MinimumItemsPath = SectionName + ":" + MinimumItemsKey;
    internal const string MinimumOfEachPath = SectionName + ":" + MinimumOfEachKey;
    internal const string LargestRatioPath = SectionName + ":" + LargestRatioKey;

    private const string SectionName = "Export";
    private const string MinimumItemsKey = "MinimumItems";
    private const string MinimumOfEachKey = "MinimumPerCategory";
    private const string LargestRatioKey = "LargestRatio";

    internal static ConfigurationSection Section { get; } =
        new(SectionName, [ConfigurationKey.Optional(MinimumItemsKey), ConfigurationKey.Optional(MinimumOfEachKey), ConfigurationKey.Optional(LargestRatioKey)]);

    /// <summary>The refusal of each limit declared with an entry that is not a name and a whole number from one, or with a name repeated.</summary>
    internal static IReadOnlyList<ConfigurationProblem> Refusals(IReadOnlyDictionary<string, string> values) =>
        MetricsConfiguration.Refusals(values, [MinimumItemsPath, MinimumOfEachPath, LargestRatioPath]);

    /// <summary>The limits of the domain; none where it has none declared. The configuration has been judged before.</summary>
    internal static ExportFloors Floors(IReadOnlyDictionary<string, string> values, string domain) =>
        new(Of(values, MinimumItemsPath, domain), Of(values, MinimumOfEachPath, domain), Of(values, LargestRatioPath, domain));

    private static int? Of(IReadOnlyDictionary<string, string> values, string path, string domain) =>
        MetricsConfiguration.Declared(values, path).TryGetValue(domain, out var limit) ? limit : null;
}
