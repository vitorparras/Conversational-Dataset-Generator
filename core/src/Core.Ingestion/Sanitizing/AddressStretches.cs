namespace Core.Ingestion.Sanitizing;

/// <summary>
/// Finds, for the swap alone, every stretch between spaces that holds an electronic address of any form: a letter or a digit before the at sign and a dot after it with a letter or a digit past it.
/// It is wider than <see cref="AddressTraces"/>, which holds the whole production when it is wrong: this one only widens what was already to become a marker.
/// </summary>
internal static class AddressStretches
{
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
        foreach (var point in stretch)
        {
            if (!IdentifierPoints.IsInvisible(point) && IdentifierPoints.IsWord(point))
            {
                if (hasDot)
                {
                    return true;
                }

                hasName = true;
            }

            hasAt |= hasName && IdentifierWords.IsAt(point);
            hasDot |= hasAt && IdentifierWords.IsAnyDot(point);
        }

        return false;
    }
}
