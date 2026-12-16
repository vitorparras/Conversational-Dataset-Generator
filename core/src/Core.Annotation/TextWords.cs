using System.Globalization;

namespace Core.Annotation;

/// <summary>
/// The words of a text a person may say they did not understand. The server cuts them, so that the page sends the place of a word in this list and never the word.
/// </summary>
public static class TextWords
{
    /// <summary>The words of the text in its order, each one once whatever its case, as it was first written.</summary>
    /// <param name="text">The text shown.</param>
    public static IReadOnlyList<string> Of(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return [.. Every(text).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    private static IEnumerable<string> Every(string text)
    {
        var at = 0;
        while (at < text.Length)
        {
            if (!char.IsLetterOrDigit(text[at]))
            {
                at++;
                continue;
            }

            var first = at;
            while (Continues(text, at))
            {
                at++;
            }

            yield return text[first..at];
        }
    }

    // A hyphen or an apostrophe is of the word only between two letters; an accent written apart goes with its letter.
    private static bool Continues(string text, int at) => at < text.Length
        && (char.IsLetterOrDigit(text[at])
            || text[at] == '_'
            || CharUnicodeInfo.GetUnicodeCategory(text[at]) is UnicodeCategory.NonSpacingMark
            || (text[at] is '-' or '\'' or '’' && at + 1 < text.Length && char.IsLetterOrDigit(text[at + 1])));
}
