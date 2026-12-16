using System.Globalization;

namespace Core.Boundary.Text;

/// <summary>The opening of a text too long to be shown whole, cut between two characters as a person sees them, so that no emoji or accented letter comes out in half.</summary>
public static class TextOpening
{
    /// <summary>The longest opening of the text that fits; the whole text when it fits, and nothing when not even the first character does.</summary>
    /// <param name="text">The text to show the opening of.</param>
    /// <param name="longest">The most UTF-16 units the opening takes.</param>
    public static string Of(string text, int longest)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfNegative(longest);
        var end = 0;
        while (end < text.Length)
        {
            var next = end + StringInfo.GetNextTextElementLength(text, end);
            if (next > longest)
            {
                break;
            }

            end = next;
        }

        return text[..end];
    }
}
