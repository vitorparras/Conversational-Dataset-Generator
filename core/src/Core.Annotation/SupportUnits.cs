using System.Buffers;
using Core.Boundary.Contracts;

namespace Core.Annotation;

/// <summary>
/// The pieces of a text a person marks as support (requirement 024): the whole message first, then each of its sentences, with limits in code points. The server cuts them, so the
/// browser never says where a piece starts or ends.
/// </summary>
public static class SupportUnits
{
    private static readonly SearchValues<char> Stops = SearchValues.Create(".!?…");

    private static readonly SearchValues<char> Closers = SearchValues.Create("\"'”’»)]");

    /// <summary>The pieces of the text: the whole alone when it has a single sentence, and none when it is empty.</summary>
    /// <param name="text">The text shown.</param>
    /// <param name="boundaries">The converter of the core.</param>
    public static IReadOnlyList<SupportUnit> Of(string text, ITextBoundaries boundaries)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(boundaries);
        if (text.Length == 0)
        {
            return [];
        }

        var units = new List<SupportUnit> { new(SupportUnit.Whole, 0, boundaries.CodePointCount(text)) };
        var sentences = Sentences(text).ToList();
        if (sentences.Count < 2)
        {
            return units;
        }

        // The count goes on from the sentence before: counting each one from the start of the text would be quadratic in a long document.
        var (read, at) = (0, 0);
        foreach (var (first, end) in sentences)
        {
            var start = at + boundaries.CodePointCount(text[read..first]);
            at = start + boundaries.CodePointCount(text[first..end]);
            read = end;
            units.Add(new SupportUnit(units.Count, start, at));
        }

        return units;
    }

    private static IEnumerable<(int First, int End)> Sentences(string text)
    {
        var at = 0;
        while (at < text.Length)
        {
            if (char.IsWhiteSpace(text[at]))
            {
                at++;
                continue;
            }

            var end = EndOf(text, at);
            yield return (at, end);
            at = end;
        }
    }

    // A sentence ends at its stops, with the quotes and brackets that close it, when a space or the end follows; or at the last word of the line.
    // shortcut: an abbreviation followed by a space ends a sentence, and the person marks the two pieces; a list of abbreviations is for when that gets in the way.
    private static int EndOf(string text, int first)
    {
        var (at, end) = (first, first);
        while (at < text.Length && text[at] != '\n')
        {
            if (Stops.Contains(text[at]))
            {
                end = Past(text, Past(text, at, Stops), Closers);
                if (end == text.Length || char.IsWhiteSpace(text[end]))
                {
                    return end;
                }

                at = end;
                continue;
            }

            at++;
            if (!char.IsWhiteSpace(text[at - 1]))
            {
                end = at;
            }
        }

        return end;
    }

    private static int Past(string text, int at, SearchValues<char> run)
    {
        var length = text.AsSpan(at).IndexOfAnyExcept(run);
        return length < 0 ? text.Length : at + length;
    }
}
