using System.Text.RegularExpressions;
using Core.Tests.Architecture.CodeRules;

namespace Core.Tests.Architecture.Boundaries;

/// <summary>
/// The chain of custody is only added to and read: no statement in the code updates, deletes from, truncates, merges into or upserts over <c>custody_event</c>, so that no route,
/// method or script rebuilds a link. The database refuses the same operations for every role (migration 0009); this is the half that stops the code from asking.
/// </summary>
internal static partial class CustodyChainRewriteRules
{
    /// <summary>Every string expression in the files, taken whole, whose text reads as a statement changing the table of the events.</summary>
    public static IEnumerable<Violation> Check(IEnumerable<SourceFile> files) =>
        StatementTexts.In(files)
            .Where(found => Rewrites(found.Text))
            .Select(found => new Violation(
                found.Path, found.Line, "a statement changes the table of the custody events; the chain is only added to and read, and no code rebuilds a link"));

    private static bool Rewrites(string text) => Changing().IsMatch(text) || Truncating().IsMatch(text) || (Table().IsMatch(text) && Upserting().IsMatch(text));

    // SQL lets blanks surround the dot and quotes surround the names; the table is named with or without the schema.
    [GeneratedRegex(
        @"\b(?:UPDATE|DELETE\s+FROM|TRUNCATE(?:\s+TABLE)?|MERGE\s+INTO)\s+(?:ONLY\s+)?(?:""?public""?\s*\.\s*)?""?custody_event""?(?![\w])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 2000)]
    private static partial Regex Changing();

    // TRUNCATE takes a list of tables, and the table of the events may come after others.
    [GeneratedRegex(
        @"\bTRUNCATE(?:\s+TABLE)?\s+(?:[^;,]+,\s*)+(?:ONLY\s+)?(?:""?public""?\s*\.\s*)?""?custody_event""?(?![\w])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 2000)]
    private static partial Regex Truncating();

    [GeneratedRegex(@"(?<![\w])""?custody_event""?(?![\w])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
    private static partial Regex Table();

    [GeneratedRegex(@"\bON\s+CONFLICT\b.*\bDO\s+UPDATE\b", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
    private static partial Regex Upserting();
}
