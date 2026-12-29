using Core.Ingestion.Contracts.Residue;

namespace Core.Export.Auditing;

/// <summary>
/// The names of a map by their words run together, so that a text is read once for all of them, whatever separates the words of a name in it, and the parts of those of more than one word, which
/// the cleaning may leave beside the marker of a contact.
/// </summary>
internal sealed class NameIndex
{
    private static readonly HashSet<string> Particles = new(["de", "da", "do", "das", "dos"], StringComparer.Ordinal);

    private readonly Dictionary<string, int> wordsOf = new(StringComparer.Ordinal);
    private readonly HashSet<string> notLast = new(StringComparer.Ordinal);
    private readonly HashSet<string> notFirst = new(StringComparer.Ordinal);
    private readonly HashSet<(string Word, string Next)> neighbours = [];
    private readonly int longest;
    private readonly int mostWords;

    internal NameIndex(IEnumerable<IReadOnlyList<ResidueWord>> names)
    {
        foreach (var words in names)
        {
            var joined = string.Concat(words.Select(word => word.Text));

            // shortcut: a name of one letter would block every text; read it when a map shows one that names somebody.
            if (joined.Count(char.IsLetter) > 1)
            {
                var count = words.Count(word => word.Spaced || word.Text.Any(char.IsLetter));
                wordsOf[joined] = Math.Max(count, wordsOf.GetValueOrDefault(joined));
                longest = Math.Max(longest, joined.Length);
                for (var next = 1; count > 1 && next < words.Count; next++)
                {
                    _ = notLast.Add(words[next - 1].Text);
                    _ = notFirst.Add(words[next].Text);
                    _ = neighbours.Add((words[next - 1].Text, words[next].Text));
                }

                mostWords = Math.Max(mostWords, words.Count - 1);
            }
        }
    }

    /// <summary>The names in the words, and the parts beside the marker of a contact that are inside none of them.</summary>
    internal IEnumerable<ResidueSpan> Find(IReadOnlyList<ResidueWord> words)
    {
        var covered = 0;
        for (var at = 0; at < words.Count; at++)
        {
            if (LongestAt(words, at) is { } name)
            {
                covered = name.Kind == ResidueKind.MapName ? Math.Max(covered, name.End) : covered;
                yield return name;
            }

            if (PartAt(words, at) is { } part && part.End > covered)
            {
                covered = part.End;
                yield return part;
            }
        }
    }

    /// <summary>Whether a word tells of somebody beside a contact: a particle, a letter or a number stands there in any text.</summary>
    private static bool Tells(string word) => word.Count(char.IsLetter) > 1 && !Particles.Contains(word);

    /// <summary>
    /// The longest run that starts at the word, of words that follow one another in the names of the map, right before the marker of a contact and not ending in the last word of a name, or right after
    /// it and not starting in the first. The address takes the words it touches, so that the cleaning leaves neither there. A run may go on from a name into another that shares a word with it.
    /// </summary>
    private ResidueSpan? PartAt(IReadOnlyList<ResidueWord> words, int first)
    {
        var (found, tells, word) = (default(ResidueSpan), false, words[first]);
        var isAfter = word.IsAfterContact && notFirst.Contains(word.Text);
        for (var at = first; at - first < mostWords; at++)
        {
            tells |= Tells(word.Text);
            if (tells && (isAfter || (word.IsBeforeContact && notLast.Contains(word.Text))))
            {
                found = new ResidueSpan(words[first].Start, word.End, ResidueKind.MapName);
            }

            if (word.IsBeforeContact || at + 1 == words.Count || !neighbours.Contains((word.Text, words[at + 1].Text)))
            {
                break;
            }

            word = words[at + 1];
        }

        return found;
    }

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
