using System.Text.RegularExpressions;
using Core.Tests.Architecture.CodeRules;

namespace Core.Tests.Architecture.Boundaries;

/// <summary>
/// An annotation is written once: no statement in the code and no script of the database updates, deletes from, truncates, merges into or upserts over <c>content.annotation</c>,
/// whatever became of its category. A statement is judged as <see cref="StatementTexts"/> reads it, and a script by its whole text, where the table always comes with its schema.
/// </summary>
internal static partial class AnnotationRewriteRules
{
    private const string Message = "a statement changes the table of the annotations; an annotation stays as it was made, and no code rewrites its label";

    /// <summary>Every script of the database under the production directory.</summary>
    public static IReadOnlyList<string> ProductionScripts() => [.. SourceTree.EnumerateSources(Path.Combine(SourceTree.CoreRoot, "src"), "*.sql")];

    /// <summary>Every string expression in the files, taken whole, and every place of the scripts that reads as a statement changing the table of the annotations.</summary>
    public static IEnumerable<Violation> Check(IEnumerable<SourceFile> files, IEnumerable<string> scripts) =>
        StatementTexts.In(files).Where(found => Rewriting().IsMatch(found.Text)).Select(found => new Violation(found.Path, found.Line, Message))
            .Concat(scripts.SelectMany(InScript));

    private static IEnumerable<Violation> InScript(string path)
    {
        var text = File.ReadAllText(path);
        return Rewriting().Matches(text).Select(match => new Violation(path, text.AsSpan(0, match.Index).Count('\n') + 1, Message));
    }

    // SQL lets blanks surround the dot and quotes surround the names, and TRUNCATE takes a list where the table may come after others.
    [GeneratedRegex(
        @"\b(?:(?:UPDATE|DELETE\s+FROM|MERGE\s+INTO)\s+(?:ONLY\s+)?|TRUNCATE\s+(?:TABLE\s+)?(?:[^;,]+,)*\s*(?:ONLY\s+)?|INSERT\s+INTO\s+(?=[^;]*\bDO\s+UPDATE\b))""?content""?\s*\.\s*""?annotation""?(?!\w)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 2000)]
    private static partial Regex Rewriting();
}
