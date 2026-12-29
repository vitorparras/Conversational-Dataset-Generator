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
    private readonly HashSet<string> beginnings = new(StringComparer.Ordinal);
    private readonly HashSet<string> ends = new(StringComparer.Ordinal);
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
                for (var cut = 1; count > 1 && cut < words.Count; cut++)
                {
                    Keep(beginnings, words.Take(cut));
                    Keep(ends, words.Skip(cut));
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

    /// <summary>Keeps a part of a name when some word of it is more than a particle, a letter or a number: those stand beside a contact in any text.</summary>
    private static void Keep(HashSet<string> parts, IEnumerable<ResidueWord> part)
    {
        string[] texts = [.. part.Select(word => word.Text)];
        if (Array.Exists(texts, text => text.Count(char.IsLetter) > 1 && !Particles.Contains(text)))
        {
            _ = parts.Add(string.Join(' ', texts));
        }
    }

    /// <summary>
    /// The longest part of a name that starts at the word: the beginning of one, right before the marker of a contact, or the end of one, right after it. The cleaning takes the other words with the
    /// address, so that only the beginning is left before it and only the end after it.
    /// </summary>
    private ResidueSpan? PartAt(IReadOnlyList<ResidueWord> words, int first)
    {
        var (found, read) = (default(ResidueSpan), string.Empty);
        for (var (at, isCut) = (first, false); at < words.Count && at - first < mostWords && !isCut; at++)
        {
            read = at == first ? words[at].Text : $"{read} {words[at].Text}";
            isCut = words[at].IsBeforeContact;
            if ((isCut && beginnings.Contains(read)) || (words[first].IsAfterContact && ends.Contains(read)))
            {
                found = new ResidueSpan(words[first].Start, words[at].End, ResidueKind.MapName);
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
