using Core.Ingestion.Contracts.Residue;

namespace Core.Export.Auditing;

/// <summary>
/// The names of a map by their words run together, so that a text is read once for all of them, whatever separates the words of a name in it, and the parts of those of more than one word, which
/// the cleaning may leave beside the marker of a contact.
/// </summary>
internal sealed class NameIndex
{
    // shortcut: a part has eight words at most, so that a long name costs in line with its words; raise it when a finding must cover more, since the words nearest to the contact block anyway.
    private const int MostWords = 8;

    private static readonly HashSet<string> Particles = new(["de", "da", "do", "das", "dos"], StringComparer.Ordinal);

    private readonly Dictionary<string, int> wordsOf = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> notLast = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> notFirst = new(StringComparer.Ordinal);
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
                for (var from = 0; count > 1 && from < words.Count; from++)
                {
                    AddPartsFrom(words, from);
                }

                mostWords = Math.Max(mostWords, Math.Min(MostWords, words.Count - 1));
            }
        }
    }

    /// <summary>The names in the words, and the parts beside the marker of a contact that are inside none of them; of a name inside a longer part, only the part.</summary>
    internal IEnumerable<ResidueSpan> Find(IReadOnlyList<ResidueWord> words)
    {
        var (covered, told) = (0, 0);
        for (var at = 0; at < words.Count; at++)
        {
            var name = LongestAt(words, at);
            covered = name?.Kind == ResidueKind.MapName ? Math.Max(covered, name.End) : covered;
            var part = PartAt(words, at) is { } found && found.End > covered ? found : null;
            covered = part?.End ?? covered;
            told = part?.End ?? told;
            if (name is not null && (name.Kind != ResidueKind.MapName || name.End > told))
            {
                yield return name;
            }

            if (part is not null)
            {
                yield return part;
            }
        }
    }

    /// <summary>Whether a word tells of somebody beside a contact: a particle, a letter or a number stands there in any text.</summary>
    private static bool Tells(string word) => word.Count(char.IsLetter) > 1 && !Particles.Contains(word);

    /// <summary>Keeps the runs of words of a name that start at the word and tell of somebody, by their words run together, with how many words each has.</summary>
    private void AddPartsFrom(IReadOnlyList<ResidueWord> words, int from)
    {
        var (run, tells) = (string.Empty, false);
        for (var size = 1; size <= MostWords && from + size <= words.Count; size++)
        {
            var word = words[from + size - 1].Text;
            run = string.Concat(run, word);
            tells |= Tells(word);
            if (tells && from + size < words.Count)
            {
                notLast[run] = Math.Max(size, notLast.GetValueOrDefault(run));
            }

            if (tells && from > 0)
            {
                notFirst[run] = Math.Max(size, notFirst.GetValueOrDefault(run));
            }
        }
    }

    /// <summary>
    /// The longest run of words of a name that starts at the word, right before the marker of a contact without the last word of the name, or right after it without the first. The address takes the
    /// words it touches, so that the cleaning leaves neither there. Words of the name written as one are read, and a word of it split in pieces is not.
    /// </summary>
    private ResidueSpan? PartAt(IReadOnlyList<ResidueWord> words, int first)
    {
        var (found, joined, isOpen) = (default(ResidueSpan), string.Empty, true);
        for (var at = first; isOpen && at < words.Count && at - first < mostWords; at++)
        {
            var word = words[at];
            joined = string.Concat(joined, word.Text);
            isOpen = !word.IsBeforeContact;
            if ((words[first].IsAfterContact && notFirst.GetValueOrDefault(joined) > at - first) || (word.IsBeforeContact && notLast.GetValueOrDefault(joined) > at - first))
            {
                found = new ResidueSpan(words[first].Start, word.End, ResidueKind.MapName);
            }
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
