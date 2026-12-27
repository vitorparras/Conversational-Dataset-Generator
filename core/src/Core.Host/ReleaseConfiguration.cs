using Core.Export;
using Core.Export.Writing;
using Core.Platform.Configuration;
using ConfigurationSection = Core.Platform.Configuration.ConfigurationSection;

namespace Core.Host;

/// <summary>
/// The limits of sufficiency of each domain, below which nothing of it leaves: the fewest items, the fewest of each category and how many times the largest category may be the smallest. None has a
/// default and none is required at the start: a domain without them is refused when something of it is asked to leave.
/// Beside them, the legal basis of the installation, which the sheet of every set prints.
/// </summary>
internal static class ReleaseConfiguration
{
    internal const string MinimumItemsPath = SectionName + ":" + MinimumItemsKey;
    internal const string MinimumOfEachPath = SectionName + ":" + MinimumOfEachKey;
    internal const string LargestRatioPath = SectionName + ":" + LargestRatioKey;

    internal const string LegalBasisPath = SectionName + ":" + LegalBasisKey;
    internal const string LegalBasisAccepted = "uma linha de até 200 caracteres, com letras, números, espaço e , . ; ( ) / - §, sem endereço de página";

    private const string SectionName = "Export";
    private const string MinimumItemsKey = "MinimumItems";
    private const string MinimumOfEachKey = "MinimumPerCategory";
    private const string LargestRatioKey = "LargestRatio";
    private const string LegalBasisKey = "LegalBasis";
    private const int LongestLegalBasis = 200;

    internal static ConfigurationSection Section { get; } =
        new(SectionName, [ConfigurationKey.Optional(MinimumItemsKey), ConfigurationKey.Optional(MinimumOfEachKey), ConfigurationKey.Optional(LargestRatioKey), ConfigurationKey.Optional(LegalBasisKey)]);

    /// <summary>The refusal of each limit declared with an entry that is not a name and a whole number from one, or with a name repeated, and of a legal basis that would change the sheet it is printed in.</summary>
    internal static IReadOnlyList<ConfigurationProblem> Refusals(IReadOnlyDictionary<string, string> values) =>
    [
        .. MetricsConfiguration.Refusals(values, [MinimumItemsPath, MinimumOfEachPath, LargestRatioPath]),
        .. IsPlainLine(LegalBasis(values)) ? [] : new[] { new ConfigurationProblem(ConfigurationProblemKind.ValueNotAccepted, LegalBasisPath, LegalBasis(values), [LegalBasisAccepted]) }
    ];

    /// <summary>The legal basis the installation declares, or the one of a study by a research body where it declares none.</summary>
    internal static string LegalBasis(IReadOnlyDictionary<string, string> values) => values.GetValueOrDefault(LegalBasisPath, DatasetSheet.DefaultLegalBasis);

    /// <summary>The limits of the domain; none where it has none declared. The configuration has been judged before.</summary>
    internal static ExportFloors Floors(IReadOnlyDictionary<string, string> values, string domain) =>
        new(Of(values, MinimumItemsPath, domain), Of(values, MinimumOfEachPath, domain), Of(values, LargestRatioPath, domain));

    // What is let in is listed, and not what is kept out: no title, link, tag nor break of line can be written with these.
    private static bool IsPlainLine(string text) =>
        text.Length <= LongestLegalBasis && text.All(sign => char.IsLetterOrDigit(sign) || " ,.;()/-§".Contains(sign)) && !text.Contains("www.", StringComparison.OrdinalIgnoreCase);

    private static int? Of(IReadOnlyDictionary<string, string> values, string path, string domain) =>
        MetricsConfiguration.Declared(values, path).TryGetValue(domain, out var limit) ? limit : null;
}
