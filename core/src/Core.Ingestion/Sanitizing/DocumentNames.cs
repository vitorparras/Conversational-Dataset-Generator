namespace Core.Ingestion.Sanitizing;

/// <summary>
/// The names of the documents made of digits, written right before a number: only spaces, a line break, punctuation and the word for number stand between the two, no end of
/// sentence nor blank line. They tell a document a line break splits from numbers on lines that follow one another (issue 861).
/// </summary>
internal static class DocumentNames
{
    /// <summary>The names, each between bars, read in any case.</summary>
    private const string Names = "|CPF|CNPJ|RG|PIS|IMEI|";

    /// <summary>The ways to write the word for number, and the words of "CPF/MF" and "CPF sob o nº", each between bars, read in any case.</summary>
    private const string NumberWords = "|n|º|nº|no|número|numero|mf|sob|o|";

    /// <summary>Whether the name of a document comes right before the position given.</summary>
    internal static bool ComeBefore(string[] text, int start)
    {
        var word = WordBefore(text, start);
        while (IsAmong(NumberWords, text, word))
        {
            word = WordBefore(text, word.Start.Value);
        }

        return IsAmong(Names, text, word);
    }

    private static bool IsAmong(string words, string[] text, Range word) =>
        words.Contains($"|{IdentifierPoints.VisibleText(text, word.Start.Value, word.End.Value).Replace(".", "", StringComparison.Ordinal)}|", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Where the letters before the position given are, with the dots between them, past what is neither a letter nor a digit; empty when a digit, an end of sentence or a
    /// blank line comes first.
    /// </summary>
    private static Range WordBefore(string[] text, int start)
    {
        var (end, breaks) = (start, 0);
        while (end > 0 && (IdentifierPoints.IsInvisible(text[end - 1]) || !(IdentifierPoints.IsWord(text[end - 1]) || IdentifierPoints.IsDigit(text[end - 1]))))
        {
            end--;
            breaks += IsNewLine(text, end) ? 1 : 0;
            if (breaks > 1 || EndsASentence(text, end))
            {
                return end..end;
            }
        }

        var at = end;
        while (at > 0 && IsInWord(text, at - 1))
        {
            at--;
        }

        return at..end;
    }

    /// <summary>A line break, the two code points of "\r\n" counting once.</summary>
    private static bool IsNewLine(string[] text, int at) => IdentifierPoints.IsBreak(text[at]) && !(text[at] == "\r" && text[at + 1] == "\n");

    /// <summary>A letter, a character nobody sees, or a dot right after a letter, as in "C.P.F".</summary>
    private static bool IsInWord(string[] text, int at) =>
        IdentifierPoints.IsInvisible(text[at]) || IsLetter(text, at) || (text[at] == "." && IsLetter(text, at - 1));

    /// <summary>A full stop, an ellipsis or a mark of exclamation or question; not the dot of a lone letter, as in "n." and "C.P.F.".</summary>
    private static bool EndsASentence(string[] text, int at) => text[at] is "." or "!" or "?" or "…" && !(text[at] == "." && IsLoneLetter(text, at - 1));

    private static bool IsLoneLetter(string[] text, int at) => IsLetter(text, at) && !IsLetter(text, at - 1);

    private static bool IsLetter(string[] text, int at) => at >= 0 && char.IsLetter(text[at], 0);
}
