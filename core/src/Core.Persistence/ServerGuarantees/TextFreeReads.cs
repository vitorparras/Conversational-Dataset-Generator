using System.Collections.Frozen;
using System.Text.RegularExpressions;
using Core.Persistence.Content;
using Core.Persistence.Content.Sealing;

namespace Core.Persistence.ServerGuarantees;

/// <summary>
/// The reads of a table of texts that open none of its texts, and so leave no event in the chain. A statement is one of them only when it is, word
/// for word, a query of the system, and what that query takes of the table is only columns kept in clear, wrapped keys or the digest of a sealed
/// value. A statement that is no query of the system, or a query written in a form this class does not read, is a read of the text.
/// </summary>
internal static class TextFreeReads
{
    /// <summary>
    /// The words that open a parenthesis with nothing hidden behind it. A function whose name is not one of them may read the table itself, and FROM
    /// and JOIN open one only for a SELECT, since a join in parentheses can be given another name and taken whole by it.
    /// </summary>
    private const string Opening = "AND|ANY|AS|COALESCE|CONFLICT|EXTRACT|FILTER|IN|NOT|NULLIF|OVER|count|greatest|max|split_part|unnest";

    /// <summary>What hides what a query takes: a comment, a quoted name, every column at once, a join or columns given another name, a view, or a function that is not one of the server's own.</summary>
    private const string Unread =
        @"--|""|(?<!\()\*|\bNATURAL\b|\bTABLE\b|_to_xml|\bpublic\.(?!custody_event\b)|,\s*\((?!SELECT\b)[^;]*\bJOIN\b|\bcontent\.\w+\s+AS\s+\w+\s*\("
        + @"|(?<!INTO )\b(?!pg_catalog\.)\w+\.\w+\s*\(|(?<![\w.])(?<!AS )(?!(?:" + Opening + @")\b)[^\W\d]\w*\s*\((?!SELECT\b)";

    private static readonly Regex Hidden = Of(Unread);

    /// <summary>A parameter by the name the query gives it, which the server never logs.</summary>
    private static readonly Regex Named = Of(@"@\w+");

    /// <summary>A parameter by the number the driver puts in the place of its name.</summary>
    private static readonly Regex Numbered = Of(@"\$[0-9]+");

    private static readonly FrozenDictionary<string, FrozenSet<string>> Queries = ContentColumns.Protected
        .Select(column => column.Table).Distinct(StringComparer.Ordinal)
        .ToFrozenDictionary(
            table => $"content.{table}",
            table => ContentQueries.All.Values.Where(query => TakesNoText(table, query)).Select(query => Named.Replace(query, "$$")).ToFrozenSet(StringComparer.Ordinal),
            StringComparer.Ordinal);

    /// <summary>Whether the statement the server logged for the object is a query of the system that opens no text of it.</summary>
    /// <param name="objectName">The object of the line, with its schema.</param>
    /// <param name="statement">The statement as the server logged it.</param>
    internal static bool Holds(string objectName, string statement) => Queries.TryGetValue(objectName, out var free) && free.Contains(Numbered.Replace(statement, "$$"));

    /// <summary>Whether the query reads the table, without its schema, and reaches no text of it anywhere in the query.</summary>
    internal static bool TakesNoText(string table, string query)
    {
        var texts = string.Join('|', ContentColumns.Protected.Where(column => column.Table == table && !IsKey(column)).Select(column => column.Name));
        var source = Of($@"\bcontent\.{table}\b(?:\s+(?:AS\s+)?(?!(?:WHERE|UNION)\b)(?<alias>[^\W\d]\w*))?");

        // The columns of the list are stored sealed, so the digest is of the sealed value, and no guess of the text can be tried against it.
        var digest = Of($@"\bpg_catalog\.sha256\(pg_catalog\.convert_to\((?:COALESCE\(\w+\.(?:{texts})::text, ''\)|\w+\.(?:{texts})::text), 'UTF8'\)\)");
        var rest = digest.Replace(query, string.Empty);
        return source.IsMatch(rest)
            && !Hidden.IsMatch(rest)
            && !Of($@"\b(?:{texts})\b").IsMatch(rest)
            && source.Matches(rest).Select(match => match.Groups["alias"].Value).Where(alias => alias.Length > 0).Append(table)
                .All(alias => TakesOnlyClearColumns(table, alias, source.Replace(rest, string.Empty)));
    }

    /// <summary>Whether every use of the alias names a column kept in clear or a key, once no text is named in the query; the alias alone is the whole row.</summary>
    private static bool TakesOnlyClearColumns(string table, string alias, string query) =>
        Of($@"\b{alias}\b(?:\.(?<column>\w+))?").Matches(query).Select(match => match.Groups["column"].Value)
            .All(name => ContentColumns.Clear.Any(column => column.Table == table && Same(column.Name, name))
                || ContentColumns.Protected.Any(column => column.Table == table && Same(column.Name, name)));

    private static bool IsKey(ProtectedColumn column) => column.Name == ContentColumns.ItemKey.Name;

    private static bool Same(string column, string name) => string.Equals(column, name, StringComparison.OrdinalIgnoreCase);

    // The server reads a name in any case as the same name.
    private static Regex Of(string pattern) => new(pattern, RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, Regex.InfiniteMatchTimeout);
}
