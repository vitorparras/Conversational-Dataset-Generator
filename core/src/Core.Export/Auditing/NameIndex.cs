using Core.Ingestion.Contracts.Residue;

namespace Core.Export.Auditing;

/// <summary>The names of a map by their words run together, so that a text is read once for all of them, whatever separates the words of a name in it.</summary>
internal sealed class NameIndex
{
    private readonly Dictionary<string, int> wordsOf = new(StringComparer.Ordinal);
    private readonly int longest;

    internal NameIndex(IEnumerable<IReadOnlyList<ResidueWord>> names)
    {
        foreach (var words in names)
        {
            var joined = string.Concat(words.Select(word => word.Text));

            // shortcut: a name of one letter would block every text; read it when a map shows one that names somebody.
            if (joined.Count(char.IsLetter) > 1)
            {
                wordsOf[joined] = Math.Max(words.Count(word => word.Spaced || word.Text.Any(char.IsLetter)), wordsOf.GetValueOrDefault(joined));
                longest = Math.Max(longest, joined.Length);
            }
        }
    }

    internal IEnumerable<ResidueSpan> Find(IReadOnlyList<ResidueWord> words) =>
        Enumerable.Range(0, words.Count).Select(at => LongestAt(words, at)).OfType<ResidueSpan>();

    /// <summary>
    /// The longest name that starts at the word, or else the longest that may be one. Pieces with no space between them are one, and letters written one by one spell a name. A name of
    /// more than one word, joined by a space, a hyphen or another mark, is found however it is spaced; one of a single word, split by a space, is only suspected, since "li a" may be a coincidence.
    /// </summary>
    private ResidueSpan? LongestAt(IReadOnlyList<ResidueWord> words, int first)
    {
        var (found, suspected) = (default(ResidueSpan), default(ResidueSpan));
        var (joined, spelled, pieces) = (string.Empty, true, 0);
        for (var at = first; at < words.Count && joined.Length + words[at].Text.Length <= longest; at++)
        {
            joined = string.Concat(joined, words[at].Text);
            pieces += at == first || words[at].Spaced ? 1 : 0;
            spelled &= words[at].Text.Length == 1;
            if (wordsOf.TryGetValue(joined, out var count))
            {
                var isName = spelled || count > 1 || pieces <= count;
                found = isName ? new ResidueSpan(words[first].Start, words[at].End, ResidueKind.MapName) : found;
                suspected = isName ? suspected : new ResidueSpan(words[first].Start, words[at].End, ResidueKind.SuspectedName);
            }
        }

        return found ?? suspected;
    }
}
