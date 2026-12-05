namespace Core.Ingestion.Sanitizing;

/// <summary>
/// The names of the documents made of digits, written right before a number: only spaces, line breaks, punctuation and the word for number stand between the two. They tell a
/// document a line break splits from numbers on lines that follow one another (issue 861).
/// </summary>
internal static class DocumentNames
{
    /// <summary>The names, each between bars, read in any case.</summary>
    private const string Names = "|CPF|CNPJ|RG|PIS|IMEI|";

    /// <summary>The ways to write the word for number, each between bars, read in any case.</summary>
    private const string NumberWords = "|n|º|nº|no|número|";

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
        words.Contains($"|{IdentifierPoints.VisibleText(text, word.Start.Value, word.End.Value)}|", StringComparison.OrdinalIgnoreCase);

    /// <summary>Where the letters before the position given are, past what is neither a letter nor a digit; empty when a digit comes first.</summary>
    private static Range WordBefore(string[] text, int start)
    {
        var end = start;
        while (end > 0 && (IdentifierPoints.IsInvisible(text[end - 1]) || !(IdentifierPoints.IsWord(text[end - 1]) || IdentifierPoints.IsDigit(text[end - 1]))))
        {
            end--;
        }

        var at = end;
        while (at > 0 && (IdentifierPoints.IsInvisible(text[at - 1]) || char.IsLetter(text[at - 1], 0)))
        {
            at--;
        }

        return at..end;
    }
}
