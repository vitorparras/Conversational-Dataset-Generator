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
    /// <summary>What hides what a query takes: a comment, a quoted name, every column at once, columns given other names, a view, or a function that is not one of the server's own.</summary>
    private const string Unread =
        @"--|/\*|""|(?<!\()\*|\b(?:NATURAL|TABLE|select|from|as)\b|\bpublic\.(?!custody_event\b)|(?<!INTO )\b(?!pg_catalog\.)\w+\.\w+\s*\("
        + @"|(?<![\w.])(?<!AS )(?!(?:count|max|coalesce|greatest|split_part|unnest)\b)[a-z_]\w*\s*\(|\bcontent\.\w+\s+(?:AS\s+)?[a-z]\w*\s*\(";

    private static readonly Regex Hidden = Of(Unread);

    /// <summary>A parameter, by the name the query gives it or by the number the driver puts in its place.</summary>
    private static readonly Regex Parameter = Of(@"@\w+|\$[0-9]+");

    private static readonly FrozenDictionary<string, FrozenSet<string>> Queries = ContentColumns.Protected
        .Select(column => column.Table).Distinct(StringComparer.Ordinal)
        .ToFrozenDictionary(
            table => $"content.{table}",
            table => ContentQueries.All.Values.Where(query => TakesNoText(table, query)).Select(Unnamed).ToFrozenSet(StringComparer.Ordinal),
            StringComparer.Ordinal);

    /// <summary>Whether the statement the server logged for the object is a query of the system that opens no text of it.</summary>
    /// <param name="objectName">The object of the line, with its schema.</param>
    /// <param name="statement">The statement as the server logged it.</param>
    internal static bool Holds(string objectName, string statement) => Queries.TryGetValue(objectName, out var free) && free.Contains(Unnamed(statement));

    /// <summary>Whether the query reads the table, without its schema, and reaches no text of it anywhere in the query.</summary>
    internal static bool TakesNoText(string table, string query)
    {
        var texts = string.Join('|', ContentColumns.Protected.Where(column => column.Table == table && !IsKey(column)).Select(column => column.Name));
        var source = Of($@"\bcontent\.{table}\b(?:\s+(?:AS\s+)?(?<alias>[a-z]\w*))?");

        // The columns of the list are stored sealed, so the digest is of the sealed value, and no guess of the text can be tried against it.
        var digest = Of($@"\bpg_catalog\.sha256\(pg_catalog\.convert_to\((?:COALESCE\((?:\w+\.)?(?:{texts})::text, ''\)|(?:\w+\.)?(?:{texts})::text), 'UTF8'\)\)");
        var rest = digest.Replace(query, string.Empty);
        return source.IsMatch(rest)
            && !Hidden.IsMatch(rest)
            && !Of($@"\b(?:{texts})\b").IsMatch(rest)
            && source.Matches(rest).Select(match => match.Groups["alias"].Value).Where(alias => alias.Length > 0).Append(table)
                .All(alias => TakesOnlyClearColumns(table, alias, source.Replace(rest, string.Empty)));
    }

    /// <summary>Whether every use of the alias names a column kept in clear or a key; the alias alone is the whole row.</summary>
    private static bool TakesOnlyClearColumns(string table, string alias, string query) =>
        Of($@"(?<![\w.@$]){alias}\b(?:\.(?<column>\w+))?").Matches(query).Select(match => match.Groups["column"].Value)
            .All(name => ContentColumns.Clear.Any(column => column.Table == table && column.Name == name)
                || ContentColumns.Protected.Any(column => column.Table == table && IsKey(column) && column.Name == name));

    private static bool IsKey(ProtectedColumn column) => column.Name == ContentColumns.ItemKey.Name;

    private static string Unnamed(string statement) => Parameter.Replace(statement, "$$");

    private static Regex Of(string pattern) => new(pattern, RegexOptions.CultureInvariant, Regex.InfiniteMatchTimeout);
}
