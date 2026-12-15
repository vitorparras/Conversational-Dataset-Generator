using System.Text.Json;
using System.Text.RegularExpressions;
using Core.Tests.Architecture.CodeRules;

namespace Core.Tests.Architecture.Boundaries;

/// <summary>
/// The categories and the axes are configuration, so no file of production names one, as text, as type or as constant. The search is for the identifiers of the rehearsal taxonomies
/// and not for the word category, which the code uses for other things.
/// </summary>
internal static class TaxonomyIdentifierRules
{
    private static readonly string[] Folders = ["taxonomy", "taxonomy-second"];

    /// <summary>The identifiers of the categories and of the axes of every rehearsal taxonomy.</summary>
    public static IReadOnlyList<string> Identifiers() =>
        [.. Folders.SelectMany(folder => SourceTree.EnumerateSources(Path.Combine(SourceTree.CoreRoot, "tests", "fixtures", folder), "*.json")).SelectMany(IdentifiersOf).Distinct()];

    /// <summary>Every file under the production directory, of any kind, but the build output.</summary>
    public static IReadOnlyList<string> ProductionPaths() =>
        [.. SourceTree.EnumerateSources(Path.Combine(SourceTree.CoreRoot, "src"), "*")];

    /// <summary>Every line of the files given that names one of the identifiers, in any case and with the hyphens kept, swapped for underscores or dropped, as a name in C# writes them.</summary>
    public static IEnumerable<Violation> Check(IEnumerable<string> paths, IEnumerable<string> identifiers)
    {
        var named = new Regex(
            string.Join('|', identifiers.Select(identifier => Regex.Escape(identifier).Replace("-", "[-_]?", StringComparison.Ordinal))),
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
        return paths.SelectMany(path => File.ReadLines(path)
            .Select((line, index) => (Match: named.Match(line), Line: index + 1))
            .Where(found => found.Match.Success)
            .Select(found => new Violation(path, found.Line, $"{found.Match.Value}: an identifier of a taxonomy is configuration, never code")));
    }

    private static IEnumerable<string> IdentifiersOf(string path)
    {
        using var taxonomy = JsonDocument.Parse(File.ReadAllText(path));
        string[] lists = ["categories", "axes"];
        return [.. lists.SelectMany(list => taxonomy.RootElement.GetProperty(list).EnumerateArray()).Select(one => one.GetProperty("id").GetString()!)];
    }
}
