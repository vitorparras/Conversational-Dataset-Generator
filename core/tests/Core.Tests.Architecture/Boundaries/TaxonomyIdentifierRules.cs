using System.Text.Json;
using System.Text.RegularExpressions;
using Core.Tests.Architecture.CodeRules;
using Core.Tests.Support.Annotation;

namespace Core.Tests.Architecture.Boundaries;

/// <summary>
/// The categories, the axes, the reasons of the undecidable and the version are configuration, so no file of production names one, as text, as type, as constant or in its own name.
/// The search is for the identifiers of the rehearsal taxonomies and not for the word category, which the code uses for other things.
/// </summary>
internal static class TaxonomyIdentifierRules
{
    // The word the proof of the key and the receipt of the recovery open with. It holds the version of a rehearsal by chance, and changing it would refuse the ones already kept.
    private const string RecoveryWord = "cdg-ensaio-1";

    /// <summary>The identifiers of the categories, of the axes, of the reasons and of the version of every rehearsal taxonomy.</summary>
    public static IReadOnlyList<string> Identifiers() =>
        [.. RehearsalFolders.All.SelectMany(folder => SourceTree.EnumerateSources(Path.Combine(SourceTree.CoreRoot, "tests", "fixtures", folder), "*.json")).SelectMany(IdentifiersOf).Distinct()];

    /// <summary>Every file under the production directory, of any kind, but the build output.</summary>
    public static IReadOnlyList<string> ProductionPaths() =>
        [.. SourceTree.EnumerateSources(Path.Combine(SourceTree.CoreRoot, "src"), "*")];

    /// <summary>
    /// Every line of the files given that names one of the identifiers, in any case and with the hyphens kept, swapped for underscores or dropped, as a name in C# writes them; a file
    /// whose own name does is a violation at its first line.
    /// </summary>
    public static IEnumerable<Violation> Check(IEnumerable<string> paths, IEnumerable<string> identifiers)
    {
        var named = new Regex(
            string.Join('|', identifiers.Select(identifier => Regex.Escape(identifier).Replace("-", "[-_]?", StringComparison.Ordinal))),
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
        return paths.SelectMany(path => File.ReadLines(path)
            .Select((line, index) => (Text: line.Replace(RecoveryWord, string.Empty, StringComparison.OrdinalIgnoreCase), Line: index + 1))
            .Prepend((Text: Path.GetFileName(path), Line: 1))
            .Select(searched => (Match: named.Match(searched.Text), searched.Line))
            .Where(found => found.Match.Success)
            .Select(found => new Violation(path, found.Line, $"{found.Match.Value}: an identifier of a taxonomy is configuration, never code")));
    }

    private static IEnumerable<string> IdentifiersOf(string path)
    {
        using var taxonomy = JsonDocument.Parse(File.ReadAllText(path));
        var root = taxonomy.RootElement;
        string[] lists = ["categories", "axes"];
        return
        [
            root.GetProperty("version").GetString()!,
            .. lists.SelectMany(list => root.GetProperty(list).EnumerateArray()).Select(one => one.GetProperty("id").GetString()!),
            .. root.GetProperty("undecided_reasons").EnumerateArray().Select(reason => reason.GetString()!),
        ];
    }
}
