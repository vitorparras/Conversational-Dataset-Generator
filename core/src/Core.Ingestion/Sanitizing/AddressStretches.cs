namespace Core.Ingestion.Sanitizing;

/// <summary>
/// Finds, for the removal, for the swap and for the replacement of a span a person reported, every stretch between spaces that holds an electronic address of any form: a letter or a digit before the at sign and, after it, a dot with a letter or a digit past it, or the marker a step left there.
/// It is wider than <c>AddressTraces</c>, which holds the whole production when it is wrong: this one only widens what was already to become a marker.
/// </summary>
public static class AddressStretches
{
    /// <summary>The span, stretched on both sides over each address it touches; ending where one starts is not to touch it.</summary>
    /// <param name="text">The code points of the text.</param>
    /// <param name="span">The span, in code points counted from the start of the text.</param>
    public static Range Whole(IReadOnlyList<string> text, Range span)
    {
        var (start, end) = Whole([.. Find([.. text])], span.Start.Value, span.End.Value);
        return start..end;
    }

    /// <summary>The same, with the stretches of the text already found.</summary>
    internal static (int Start, int End) Whole(List<(int Start, int End)> addresses, int start, int end)
    {
        var touched = addresses.FindAll(address => address.Start < end && start < address.End);
        return (touched.Select(address => address.Start).Append(start).Min(), touched.Select(address => address.End).Append(end).Max());
    }

    /// <summary>The start and the end of each stretch that holds an address, in order.</summary>
    internal static IEnumerable<(int Start, int End)> Find(string[] text)
    {
        var start = 0;
        for (var at = 0; at <= text.Length; at++)
        {
            if (at < text.Length && !char.IsWhiteSpace(text[at], 0))
            {
                continue;
            }

            if (HoldsAddress(text.AsSpan(start, at - start)))
            {
                yield return (start, at);
            }

            start = at + 1;
        }
    }

    /// <summary>A mention, as "@zqx.zqw", has nothing before the at sign, and the dot that ends a sentence, as in "zqx@casa.", makes no domain.</summary>
    private static bool HoldsAddress(ReadOnlySpan<string> stretch)
    {
        var (hasName, hasAt, hasDot) = (false, false, false);
        for (var index = 0; index < stretch.Length; index++)
        {
            var point = stretch[index];
            if (!IdentifierPoints.IsInvisible(point) && IdentifierPoints.IsWord(point))
            {
                if (hasDot)
                {
                    return true;
                }

                hasName = true;
            }

            hasAt |= hasName && IdentifierWords.IsAt(point);
            hasDot |= hasAt && (IdentifierWords.IsAnyDot(point) || SanitizationMarkers.WidthAtStart(stretch[index..]) > 0);
        }

        return false;
    }
}
